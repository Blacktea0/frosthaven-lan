using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using FrosthavenLan;
using HarmonyLib;
using FHRL;
using FHGUI;
using FHGUI.DTO;
using FHGUI.States;
using Result=FHRL.MultiplayerGameController.Result;

namespace FHRL {
 public enum DistributionChangeType { Gain, BuyAtDiscountOptional, Lose }

 public class MultiplayerGameState {
  public string ReadyCheckID;
  public readonly List<Player> Players=new List<Player>();

  public class Player {
   public bool Ready;
   public bool IsParticipant=true;
  }
 }

 public class MultiplayerGameController {
  public class Result {
   public int PlayerID { get; set; }
   public string ReadyCheckID { get; set; }
  }
 }
}

namespace FHGUI.DTO {
 public class DistributionChangeDTO {
  public DistributionChangeType ChangeType;
 }
}

namespace FHGUI.States {
 public class DistributionViewState {
  readonly DistributionChangeDTO _change;
  bool _readyCheckPassed;

  public DistributionViewState(DistributionChangeType change){
   _change=new DistributionChangeDTO { ChangeType=change };
  }

  public bool Click(bool valid){
   if(!valid||_readyCheckPassed)return false;
   _readyCheckPassed=true;
   return true;
  }
 }
}

namespace FHGUI {
 public class FHMapView {
  public bool IsSoloGame { get; set; }
  public bool IsPartyLeader { get; set; }
  public object CurrentModalState { get; set; }
  public MultiplayerGameState MultiplayerGameState { get; set; }
  public int PlayerID { get { return 0; } }
  public MultiplayerGameState.Player Player { get { return MultiplayerGameState.Players[PlayerID]; } }
 }
}

public class FHMapChoreographer {
 public readonly FHMapView View;
 public int Finishes;

 public FHMapChoreographer(FHMapView view){ View=view; }

 static class Readiness {
  internal static bool IsUnready(MultiplayerGameState.Player player){ return !player.Ready&&player.IsParticipant; }
 }

 [MethodImpl(MethodImplOptions.NoInlining)]
 public void ProcessGameResult(Result result,bool skipView){
  var state=View.MultiplayerGameState;
  if(View.IsPartyLeader&&!String.IsNullOrEmpty(state.ReadyCheckID)&&
     state.Players.FirstOrDefault(new Func<MultiplayerGameState.Player,bool>(Readiness.IsUnready))==null)
   ExecuteCommand("FinishReadyCheck",View.PlayerID,state.ReadyCheckID);
  GC.KeepAlive(result);
 }

 void ExecuteCommand(string command,int playerID,string checkID){
  if(command!="FinishReadyCheck"||playerID!=View.PlayerID||checkID!=View.MultiplayerGameState.ReadyCheckID)
   throw new InvalidOperationException("Unexpected campaign command");
  View.MultiplayerGameState.ReadyCheckID=null;
  Finishes++;
 }
}

class LanLootConfirmationTests {
 const string Distribution="SYNC=DISTRIBUTION_COMPLETE";
 static bool isLanHost=true;

 static void Require(bool condition,string message){
  if(!condition)throw new Exception(message);
  Console.WriteLine("PASS: "+message);
 }

 static FHMapChoreographer Campaign(string check=Distribution,DistributionChangeType change=DistributionChangeType.Gain){
  var state=new MultiplayerGameState { ReadyCheckID=check };
  state.Players.Add(new MultiplayerGameState.Player());
  state.Players.Add(new MultiplayerGameState.Player());
  return new FHMapChoreographer(new FHMapView {
   MultiplayerGameState=state, IsPartyLeader=true, CurrentModalState=new DistributionViewState(change)
  });
 }

 static Result Ready(FHMapChoreographer campaign,int sender,string id=null){
  var state=campaign.View.MultiplayerGameState;
  state.Players[sender].Ready=true;
  var result=new Result { PlayerID=sender, ReadyCheckID=id??state.ReadyCheckID };
  campaign.ProcessGameResult(result,false);
  return result;
 }

 static void ClickDone(FHMapChoreographer campaign,bool valid){
  if(((DistributionViewState)campaign.View.CurrentModalState).Click(valid))Ready(campaign,0);
 }

 static void VerifyStock(FHMapChoreographer campaign,string message){
  ClickDone(campaign,true);
  if(campaign.Finishes!=0)throw new Exception("Inactive ready-check override: "+message);
  Ready(campaign,1);
  Require(campaign.Finishes==1,message);
 }

 static int Main(){
  var harmony=new Harmony("frosthaven.tests.loot");
  try {
   var diagnostics=new List<string>();
   LanLootConfirmation.Install(harmony,typeof(LanLootConfirmationTests).Assembly,()=>isLanHost,diagnostics.Add);
   if(diagnostics.Count!=0)throw new Exception(String.Join(Environment.NewLine,diagnostics));
   Console.WriteLine("PASS: installed the scoped patch on the campaign result handler");

   var hostFirst=Campaign();
   ClickDone(hostFirst,true);
   Require(hostFirst.Finishes==1&&!hostFirst.View.MultiplayerGameState.Players[1].Ready,
    "host finishes through the game's command with the guest still unready");
   hostFirst.ProcessGameResult(new Result { PlayerID=0, ReadyCheckID=Distribution },false);
   Require(hostFirst.Finishes==1,"repeated host result never finishes the same check again");

   var guestFirst=Campaign();
   guestFirst.View.Player.IsParticipant=false;
   Ready(guestFirst,1);
   Require(guestFirst.Finishes==0,"guest cannot submit before the host even when every participant is ready");
   ClickDone(guestFirst,true);
   Require(guestFirst.Finishes==1,"host can submit after the guest has clicked");

   var invalid=Campaign();
   ClickDone(invalid,false);
   Ready(invalid,0);
   Require(invalid.Finishes==0,"a ready result without a valid Done click cannot submit loot");
   ClickDone(invalid,true);
   Require(invalid.Finishes==1,"a valid correction can be submitted after an invalid distribution");

   var stale=Campaign();
   ((DistributionViewState)stale.View.CurrentModalState).Click(true);
   stale.View.MultiplayerGameState.Players[1].Ready=true;
   Ready(stale,0,"SYNC=ScenarioRewards");
   Require(stale.Finishes==0,"a stale result cannot submit loot even if every participant is ready");
   Ready(stale,0);
   Require(stale.Finishes==1,"the matching host result submits the allocation");

   var solo=Campaign();
   solo.View.IsSoloGame=true;
   VerifyStock(solo,"solo sessions bypass the override");
   VerifyStock(Campaign("SYNC=ScenarioRewards"),"scenario rewards still wait for everyone");
   VerifyStock(Campaign("SYNC=EVENT_DISTRIBUTION_COMPLETE"),"event distribution still waits for everyone");
   VerifyStock(Campaign(change:DistributionChangeType.Lose),"resource losses still wait for everyone");
   VerifyStock(Campaign(change:DistributionChangeType.BuyAtDiscountOptional),"purchases still wait for everyone");
   var nonLeader=Campaign();
   nonLeader.View.IsPartyLeader=false;
   ClickDone(nonLeader,true);
   Ready(nonLeader,1);
   Require(nonLeader.Finishes==0,"the network host must also have the game's party leader authority");
   isLanHost=false;
   VerifyStock(Campaign(),"non-host and non-LAN sessions use the original ready check");
   isLanHost=true;

   bool rejected=false;
   try { LanLootConfirmation.RequireHostReady(new[]{new CodeInstruction(OpCodes.Ret)}).ToArray(); }
   catch(NotSupportedException){ rejected=true; }
   Require(rejected,"a changed ready-check instruction stream is rejected");
   LanLootConfirmation.Install(harmony,typeof(string).Assembly,()=>isLanHost,diagnostics.Add);
   Require(diagnostics.Count==1&&diagnostics[0].Contains("using the original ready check"),
    "compatibility failure is recorded without breaking the session");
   VerifyStock(Campaign(),"failed installation falls back to the original ready check");
   return 0;
  } catch(Exception error){
   Console.Error.WriteLine(error);
   return 1;
  } finally {
   harmony.UnpatchAll(harmony.Id);
  }
 }
}
