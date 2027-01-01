using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using FrosthavenLan;
using HarmonyLib;
using FHGUI;
using FHGUI.Modules;
using FHGUI.States;
using FHRL;
using Result=FHRL.MultiplayerGameController.Result;

namespace FHRL {
 public class MultiplayerGameState {
  public string ReadyCheckID;
  public int? PartyLeaderID=0;
  public readonly List<Player> Players=new List<Player>{new Player{ID=0},new Player{ID=1}};
  public class Player {
   public int ID;
   public bool Ready;
   public bool IsParticipant=true;
  }
 }
 public class MultiplayerGameController {
  public enum Action { None,AllPlayersReady }
  public class Result {
   public Action Action {get;set;}
   public string ReadyCheckID {get;set;}
  }
 }
}

public sealed class ButtonEvent {
 public Action Listener;
 public void Invoke(){Listener();}
}

public sealed class FHButton {
 public bool Active=true;
 public bool interactable { get; set; }
 public ButtonEvent onClick { get; private set; }
 public FHButton(){interactable=true;onClick=new ButtonEvent();}
 public bool IsActive(){return Active;}
 public bool IsInteractable(){return interactable;}
 public void UserClick(){if(IsActive()&&IsInteractable())onClick.Invoke();}
}

namespace FHGUI.Modules {
 public sealed class UIDistributionCell {
  public sealed class Params {
   public bool Enabled, IsEmpty, IsDone;
   public Action<int> OnChange;
  }
  public Params Data { get; set; }
  public bool HasAnyValidAction(){return true;}
 }

 public sealed class DistributionModule {
  public sealed class Params { public Action OnDone, OnCancel; }
  public Params Data { get; private set; }
  public readonly FHButton DoneButton=new FHButton(), CancelButton=new FHButton();
  public readonly List<UIDistributionCell> Cells=new List<UIDistributionCell>();
  public UIDistributionCell[] GetComponentsInChildren(Type type,bool includeInactive){return Cells.ToArray();}
  public DistributionModule(Action done){
   Data=new Params{OnDone=done};
   DoneButton.onClick.Listener=()=>Data.OnDone();
  }
 }

 public sealed class OutpostEventModule {
  public sealed class Option { public uint ID; }
  public sealed class Params { public readonly List<Option> Options=new List<Option>(); }
  public Params Data { get; private set; }
  public readonly List<FHButton> m_Buttons=new List<FHButton>();
  public readonly FHButton m_ProceedButton=new FHButton();
  public Action OnDone;
  public OutpostEventModule(Action done){
   Data=new Params();
   OnDone=done;
   m_ProceedButton.onClick.Listener=()=>{OnDone();m_ProceedButton.interactable=false;};
  }
 }
}

namespace FHGUI {
 public class FHMapView {
  public bool IsSoloGame { get; set; }
  public bool IsPartyLeader { get; set; }
  public FHMapViewState CurrentModalState { get; set; }
  public FHMapViewState CurrentState { get; set; }
  public MultiplayerGameState MultiplayerGameState { get; set; }
  public int PlayerID { get; set; }
  public MultiplayerGameState.Player Player { get { return MultiplayerGameState.Players[PlayerID]; } }
  public FHMapChoreographer Choreographer;
  public int Refreshes;
  public bool OwnsCheck;
  public bool IsReadyCheckOwnedByVisibleState(string id){return OwnsCheck;}
  [MethodImpl(MethodImplOptions.NoInlining)] public void LateUpdate(){GC.KeepAlive(this);}
  public void RefreshView(bool immediate){Refreshes++;}
 }
 public class FHMapViewState {
  public FHMapView View { get; private set; }
  public FHMapChoreographer Choreographer { get {return View.Choreographer;} }
  public FHMapViewState(FHMapView view){View=view;}
 }
}

namespace FHGUI.States {
 public class DistributionViewState:FHMapViewState {
  public bool _readyCheckPassed;
  public DistributionModule DistributionModule { get; private set; }
  public DistributionViewState(FHMapView view):base(view){DistributionModule=new DistributionModule(SyncAndDone);}
  [MethodImpl(MethodImplOptions.NoInlining)] void SyncAndDone(){
   _readyCheckPassed=true;
   DistributionModule.DoneButton.interactable=false;
   Choreographer.Confirm("SYNC=DISTRIBUTION_COMPLETE");
  }
 }
 public class EventDistributionViewState:FHMapViewState {
  public bool _readyCheckPassed;
  public DistributionModule DistributionModule { get; private set; }
  public EventDistributionViewState(FHMapView view):base(view){DistributionModule=new DistributionModule(SyncAndDone);}
  [MethodImpl(MethodImplOptions.NoInlining)] void SyncAndDone(){
   _readyCheckPassed=true;
   DistributionModule.DoneButton.interactable=false;
   Choreographer.Confirm("SYNC=EVENT_DISTRIBUTION_COMPLETE");
  }
 }
 public class EventsService {
  public int? Suggested;
  public bool IsOptionSuggested(int option){return Suggested==option;}
 }
 public class EventViewState:FHMapViewState {
  public OutpostEventModule EventModalModule { get; private set; }
  public EventsService EventsService { get; private set; }
  public int Suggestions;
  public EventViewState(FHMapView view,int options):base(view){
   EventsService=new EventsService();
   EventModalModule=new OutpostEventModule(SyncAndDone);
   for(int n=0;n<options;n++){
    int id=n+100;
    EventModalModule.Data.Options.Add(new OutpostEventModule.Option{ID=(uint)id});
    var button=new FHButton();
    button.onClick.Listener=()=>OnOptionSelected(id);
    EventModalModule.m_Buttons.Add(button);
   }
  }
  [MethodImpl(MethodImplOptions.NoInlining)] void OnOptionSelected(int id){
   Suggestions++;
   EventsService.Suggested=EventsService.IsOptionSuggested(id)?(int?)null:id;
  }
  [MethodImpl(MethodImplOptions.NoInlining)] void SyncAndDone(){Choreographer.Confirm("SYNC=EVENT_COMPLETE");}
 }
}

public class FakeClient {
 public List<object> _pendingCommands=new List<object>();
 public System.Collections.Concurrent.ConcurrentQueue<object> _queuedCommands=new System.Collections.Concurrent.ConcurrentQueue<object>();
}
public class FHMapChoreographer {
 public FakeClient GameClient {get;private set;}
 public int Orphans;
 public readonly FHMapView View;
 public int Finishes, Confirmations, Cancellations;
 public FHMapChoreographer(FHMapView view){View=view;GameClient=new FakeClient();}

 static class Readiness {
  internal static bool IsUnready(MultiplayerGameState.Player player){return !player.Ready&&player.IsParticipant;}
 }

 [MethodImpl(MethodImplOptions.NoInlining)]
 public void ProcessGameResult(Result result,bool skipView){
  var state=View.MultiplayerGameState;
  if(View.IsPartyLeader&&!String.IsNullOrEmpty(state.ReadyCheckID)&&
     state.Players.FirstOrDefault(new Func<MultiplayerGameState.Player,bool>(Readiness.IsUnready))==null)
   ExecuteCommand("FinishReadyCheck",new object[]{View.PlayerID,state.ReadyCheckID});
  GC.KeepAlive(result);
 }

 public void Confirm(string check){
  Confirmations++;
  View.MultiplayerGameState.ReadyCheckID=check;
  ExecuteCommand("SetReady",new object[]{View.PlayerID,true});
 }

 public void ExecuteCommand(string command,object[] parameters){
  if((int)parameters[0]!=View.PlayerID)throw new Exception("Expected command for the local player");
  if(command=="FinishReadyCheck"){
   View.MultiplayerGameState.ReadyCheckID=null;
   Finishes++;
  } else if(command=="CancelReadyCheck"){
   View.MultiplayerGameState.ReadyCheckID=null;
   Orphans++;
  } else if(command=="SetReady"){
   View.Player.Ready=(bool)parameters[1];
   if(!View.Player.Ready)Cancellations++;
  } else throw new Exception("Unexpected campaign command");
 }
}

class LanCampaignConfirmationTests {
 const string Distribution="SYNC=DISTRIBUTION_COMPLETE";
 static bool isLanGuest=true,isLanHost=true;

 static void Require(bool condition,string message){
  if(!condition)throw new Exception(message);
  Console.WriteLine("PASS: "+message);
 }

 static FHMapView Campaign(bool leader=false){
  var view=new FHMapView{PlayerID=leader?0:1,IsPartyLeader=leader,MultiplayerGameState=new MultiplayerGameState()};
  view.Choreographer=new FHMapChoreographer(view);
  return view;
 }

 static FHMapView GuestInParty(int playerId,int playerCount){
  var state=new MultiplayerGameState{PartyLeaderID=0};
  state.Players.Clear();
  for(int i=0;i<playerCount;i++)state.Players.Add(new MultiplayerGameState.Player{ID=i});
  var view=new FHMapView{PlayerID=playerId,IsPartyLeader=false,MultiplayerGameState=state};
  view.Choreographer=new FHMapChoreographer(view);
  return view;
 }

 static int Main(){
  var harmony=new Harmony("frosthaven.tests.campaign-confirmation");
  try {
   var diagnostics=new List<string>();
   var game=typeof(LanCampaignConfirmationTests).Assembly;
   LanCampaignConfirmation.Install(harmony,game,()=>isLanGuest,diagnostics.Add);
   LanHostConfirmation.Install(harmony,game,()=>isLanHost,diagnostics.Add);
   if(diagnostics.Count!=0)throw new Exception(String.Join(Environment.NewLine,diagnostics));

   var guest=Campaign();
   var distribution=new DistributionViewState(guest);
   guest.CurrentModalState=distribution;
   var done=distribution.DistributionModule.DoneButton;
   done.interactable=false;
   guest.LateUpdate();
   Require(!guest.Player.Ready,"waits for a valid item allocation before clicking Done");
   done.interactable=true;
   guest.LateUpdate();
   guest.LateUpdate();
   Require(guest.Player.Ready&&distribution._readyCheckPassed&&guest.Choreographer.Confirmations==1,
    "single distribution confirmation runs the native button once");
   done.UserClick();
   guest.LateUpdate();
   Require(!guest.Player.Ready&&!distribution._readyCheckPassed&&guest.Choreographer.Cancellations==1&&guest.Refreshes==1,
    "clicking again sends SetReady(false) and does not trigger another automatic click");
   done.UserClick();
   Require(guest.Player.Ready&&guest.Choreographer.Confirmations==2,"can manually confirm again after cancelling");
   guest.Player.Ready=false;
   distribution._readyCheckPassed=false;
   done.interactable=true;
   guest.LateUpdate();
   Require(!guest.Player.Ready&&guest.Choreographer.Confirmations==2,
    "a previous withdrawal disables automatic confirmation for this allocation even after a manual confirmation and another reset");

   var finished=Campaign();
   var finishedState=new DistributionViewState(finished);
   finished.CurrentModalState=finishedState;
   finished.LateUpdate();
   finished.LateUpdate();
   finished.MultiplayerGameState.ReadyCheckID=null;
   finished.Player.Ready=false;
   finished.LateUpdate();
   finishedState.DistributionModule.DoneButton.UserClick();
   Require(finished.Choreographer.Confirmations==1&&finished.MultiplayerGameState.ReadyCheckID==null,
    "a finished allocation cannot reopen from a still-visible Done button");

   var manual=Campaign();
   var manualState=new DistributionViewState(manual);
   manual.CurrentModalState=manualState;
   manualState.DistributionModule.DoneButton.UserClick();
   manual.LateUpdate();
   Require(manual.Choreographer.Confirmations==1&&!manualState.DistributionModule.DoneButton.interactable,
    "a manual confirmation before automation keeps the stock button behavior");

   var chosen=Campaign();
   var personal=new EventDistributionViewState(chosen);
   chosen.CurrentModalState=personal;
   personal.DistributionModule.Cells.Add(new UIDistributionCell{
    Data=new UIDistributionCell.Params{Enabled=true,OnChange=n=>{}}
   });
   chosen.LateUpdate();
   Require(!chosen.Player.Ready,"a client-editable event distribution stays manual");
   personal.DistributionModule.Cells[0].Data.Enabled=false;
   chosen.LateUpdate();
   Require(chosen.Player.Ready&&personal._readyCheckPassed,"an event distribution with only Done is confirmed");
   chosen.MultiplayerGameState.ReadyCheckID=null;
   chosen.Player.Ready=false;
   personal._readyCheckPassed=false;
   chosen.LateUpdate();
   Require(!chosen.Player.Ready,"a cancelled allocation does not click while invalid");
   personal.DistributionModule.DoneButton.interactable=true;
   chosen.LateUpdate();
   Require(chosen.Player.Ready&&chosen.Choreographer.Confirmations==2,"a new valid check can start after game cancellation");
   chosen.MultiplayerGameState.Players[0].Ready=true;
   chosen.Player.Ready=false;
   personal._readyCheckPassed=false;
   personal.DistributionModule.DoneButton.interactable=true;
   chosen.LateUpdate();
   chosen.LateUpdate();
   Require(chosen.Player.Ready&&chosen.MultiplayerGameState.Players[0].Ready&&chosen.Choreographer.Confirmations==3,
    "an adjustment keeps the guest's confirmation even if the host already restarted the same check");
   chosen.Player.Ready=false;
   personal._readyCheckPassed=false;
   personal.DistributionModule.DoneButton.interactable=true;
   personal.DistributionModule.DoneButton.UserClick();
   chosen.LateUpdate();
   Require(!chosen.Player.Ready&&chosen.Choreographer.Confirmations==3&&chosen.Choreographer.Cancellations==0,
    "clicking before a pending confirmation is restored withdraws the intent without sending another command");

   var encounter=Campaign();
   var eventState=new EventViewState(encounter,1);
   encounter.CurrentState=eventState;
   encounter.LateUpdate();
   encounter.LateUpdate();
   Require(eventState.Suggestions==1&&eventState.EventsService.Suggested==100&&encounter.Choreographer.Confirmations==0,
    "one encounter option uses the native suggestion callback without advancing the event");
   eventState.EventModalModule.m_Buttons[0].UserClick();
   encounter.LateUpdate();
   Require(eventState.Suggestions==2&&eventState.EventsService.Suggested==null,"the same option cancels the suggestion without reselection");
   encounter.CurrentState=new EventViewState(encounter,2);
   encounter.LateUpdate();
   Require(((EventViewState)encounter.CurrentState).Suggestions==0,"multiple encounter options are never picked automatically");
   var outcome=new EventViewState(encounter,0);
   encounter.CurrentState=outcome;
   encounter.LateUpdate();
   encounter.LateUpdate();
   Require(encounter.Player.Ready&&encounter.Choreographer.Confirmations==1,"the separate encounter outcome uses its native Proceed callback");
   outcome.EventModalModule.m_ProceedButton.UserClick();
   encounter.LateUpdate();
   Require(!encounter.Player.Ready&&encounter.Choreographer.Cancellations==1,"the encounter outcome can be unconfirmed");

   var host=Campaign(true);
   host.CurrentModalState=new DistributionViewState(host);
   host.LateUpdate();
   Require(host.Choreographer.Confirmations==0,"the host's button is never clicked automatically");
   host.MultiplayerGameState.ReadyCheckID=Distribution;
   host.Player.IsParticipant=false;
   host.MultiplayerGameState.Players[1].Ready=true;
   host.Choreographer.ProcessGameResult(new Result(),false);
   Require(host.Choreographer.Finishes==0,"even a host without an assigned character must confirm");
   host.Player.Ready=true;
   host.MultiplayerGameState.Players[1].Ready=false;
   host.Choreographer.ProcessGameResult(new Result(),false);
   Require(host.Choreographer.Finishes==0,"the host cannot bypass a guest's manual cancellation or uncompleted choice");
   host.MultiplayerGameState.Players[1].Ready=true;
   host.Choreographer.ProcessGameResult(new Result(),false);
   Require(host.Choreographer.Finishes==1,"the native finish command runs once when the host and guest have confirmed");

   var offline=Campaign();
   offline.CurrentModalState=new DistributionViewState(offline);
   isLanGuest=false;
   offline.LateUpdate();
   Require(!offline.Player.Ready,"automation is restricted to LAN guests");
   isLanGuest=true;
   offline.MultiplayerGameState.ReadyCheckID="SYNC=ScenarioRewards";
   offline.LateUpdate();
   Require(!offline.Player.Ready,"never starts a second ready check while another one is active");

   long nowMs=1000;
   var originalClock=LanCampaignConfirmation.NowMs;
   LanCampaignConfirmation.NowMs=()=>nowMs;
   try {
    var slow=GuestInParty(1,3);
    var prompt=new DistributionViewState(slow);
    slow.CurrentModalState=prompt;
    var client=slow.Choreographer.GameClient;
    client._pendingCommands.Add("SetReady");
    slow.LateUpdate();
    Require(!slow.Player.Ready,"a pending event confirmation blocks speculative distribution readiness");
    client._pendingCommands.Clear();
    client._queuedCommands.Enqueue("NextPhase");
    slow.LateUpdate();
    Require(!slow.Player.Ready,"wait for queued host state before opening a distribution check");
    object queued;
    client._queuedCommands.TryDequeue(out queued);
    slow.LateUpdate();
    Require(slow.Player.Ready&&slow.Choreographer.Confirmations==1,"confirm once after the queue drains");
    client._pendingCommands.Add("StartReadyCheck");
    prompt.DistributionModule.DoneButton.interactable=true;
    prompt.DistributionModule.DoneButton.UserClick();
    Require(slow.Player.Ready&&slow.Choreographer.Cancellations==0,"no speculative withdrawal behind a pending start");

    var delayed=Campaign(true);
    var map=delayed.Choreographer;
    var complete=new Result{Action=MultiplayerGameController.Action.AllPlayersReady,ReadyCheckID=Distribution};
    delayed.MultiplayerGameState.ReadyCheckID=Distribution;
    delayed.LateUpdate();
    nowMs+=4000;
    delayed.LateUpdate();
    Require(map.Orphans==0,"never cancel before a real completion");
    delayed.MultiplayerGameState.ReadyCheckID=null;
    map.ProcessGameResult(complete,false);
    delayed.MultiplayerGameState.ReadyCheckID=Distribution;
    delayed.MultiplayerGameState.Players[1].Ready=true;
    delayed.LateUpdate();
    nowMs+=2999;
    delayed.LateUpdate();
    Require(map.Orphans==0,"wait for the distribution UI to settle");
    nowMs++;
    delayed.LateUpdate();
    delayed.LateUpdate();
    Require(map.Orphans==1&&map.Finishes==0&&!delayed.Player.Ready&&delayed.MultiplayerGameState.ReadyCheckID==null,
     "cancel a late orphan once without forcing readiness or finishing a second time");
    map.ProcessGameResult(complete,false);
    delayed.MultiplayerGameState.ReadyCheckID=Distribution;
    delayed.LateUpdate();
    delayed.OwnsCheck=true;
    nowMs+=4000;
    delayed.LateUpdate();
    Require(map.Orphans==1,"a new visible distribution owns its confirmation");
    delayed.OwnsCheck=false;
    delayed.MultiplayerGameState.ReadyCheckID=null;
    map.ProcessGameResult(complete,false);
    delayed.MultiplayerGameState.ReadyCheckID="SYNC=EVENT_COMPLETE";
    delayed.LateUpdate();
    nowMs+=4000;
    delayed.LateUpdate();
    Require(map.Orphans==1,"other checks are never canceled");
    nowMs=1000;
    // 4-player relay: guests queue behind earlier guests and proceed immediately once earlier guests confirm.
    var g1=GuestInParty(1,4);
    var g2=GuestInParty(2,4);
    var g3=GuestInParty(3,4);
    var g1State=new DistributionViewState(g1);
    var g2State=new DistributionViewState(g2);
    var g3State=new DistributionViewState(g3);
    g1.CurrentModalState=g1State;
    g2.CurrentModalState=g2State;
    g3.CurrentModalState=g3State;
    g1.LateUpdate();
    g2.LateUpdate();
    g3.LateUpdate();
    Require(g1.Player.Ready&&!g2.Player.Ready&&!g3.Player.Ready,
     "in a 4-player room only the first guest confirms immediately while later guests queue");

    // Host broadcasts guest 1's confirmation to guests 2 and 3.
    g2.MultiplayerGameState.ReadyCheckID=Distribution;
    g2.MultiplayerGameState.Players[1].Ready=true;
    g3.MultiplayerGameState.ReadyCheckID=Distribution;
    g3.MultiplayerGameState.Players[1].Ready=true;
    nowMs+=50;
    g2.LateUpdate();
    g3.LateUpdate();
    Require(g2.Player.Ready&&!g3.Player.Ready,
     "second guest confirms immediately after seeing the first guest ready without waiting for timeout");

    // Host broadcasts guest 2's confirmation to guest 3.
    g3.MultiplayerGameState.Players[2].Ready=true;
    nowMs+=50;
    g3.LateUpdate();
    Require(g3.Player.Ready,"third guest confirms immediately after seeing earlier guests ready");

    // Distribution reset restarts the queue wait for later guests.
    g2.MultiplayerGameState.ReadyCheckID=null;
    g2.MultiplayerGameState.Players[1].Ready=false;
    g2.Player.Ready=false;
    g2State._readyCheckPassed=false;
    g2State.DistributionModule.DoneButton.interactable=true;
    nowMs+=1000;
    g2.LateUpdate();
    Require(!g2.Player.Ready,"after a distribution reset a later guest waits for earlier guests again");
    g2.MultiplayerGameState.ReadyCheckID=Distribution;
    g2.MultiplayerGameState.Players[1].Ready=true;
    g2.LateUpdate();
    Require(g2.Player.Ready,"after a reset the later guest restores once the earlier guest confirms");

    // Fallback timeout: if guest 1 never confirms (e.g. manual choice), later guests still confirm staggered.
    var fb2=GuestInParty(2,4);
    var fb3=GuestInParty(3,4);
    fb2.CurrentModalState=new DistributionViewState(fb2);
    fb3.CurrentModalState=new DistributionViewState(fb3);
    nowMs=5000;
    fb2.LateUpdate();
    fb3.LateUpdate();
    Require(!fb2.Player.Ready&&!fb3.Player.Ready,"later guests wait when earlier guest has not confirmed");
    nowMs=5000+LanCampaignConfirmation.QueueFallbackStepMs-1;
    fb2.LateUpdate();
    fb3.LateUpdate();
    Require(!fb2.Player.Ready&&!fb3.Player.Ready,"later guests do not fire before their staggered fallback timeout");
    nowMs=5000+LanCampaignConfirmation.QueueFallbackStepMs;
    fb2.LateUpdate();
    fb3.LateUpdate();
    Require(fb2.Player.Ready&&!fb3.Player.Ready,"second guest falls back after one step while third guest stays staggered");
    nowMs=5000+2*LanCampaignConfirmation.QueueFallbackStepMs;
    fb3.LateUpdate();
    Require(fb3.Player.Ready,"third guest falls back after two steps");

    // Non-participant earlier guest is skipped in queue order.
    var skip=GuestInParty(2,4);
    skip.MultiplayerGameState.Players[1].IsParticipant=false;
    skip.CurrentModalState=new DistributionViewState(skip);
    nowMs=9000;
    skip.LateUpdate();
    Require(skip.Player.Ready,"non-participant earlier guests are skipped when computing queue rank");

    // Manual click while queued is respected as manual.
    var manualQueued=GuestInParty(2,4);
    var mqState=new DistributionViewState(manualQueued);
    manualQueued.CurrentModalState=mqState;
    nowMs=10000;
    manualQueued.LateUpdate();
    Require(!manualQueued.Player.Ready,"queued guest waits initially before manual click");
    mqState.DistributionModule.DoneButton.UserClick();
    nowMs=10000+LanCampaignConfirmation.QueueFallbackStepMs;
    manualQueued.LateUpdate();
    Require(manualQueued.Player.Ready&&manualQueued.Choreographer.Confirmations==1&&!mqState.DistributionModule.DoneButton.interactable,
     "manual click while queued keeps stock manual confirmation behavior");
   } finally {
    LanCampaignConfirmation.NowMs=originalClock;
   }
   if(diagnostics.Count!=0)throw new Exception(String.Join(Environment.NewLine,diagnostics));

   bool rejected=false;
   try{LanHostConfirmation.RequireHostReady(new[]{new CodeInstruction(OpCodes.Ret)}).ToArray();}
   catch(NotSupportedException){rejected=true;}
   Require(rejected,"different host ready-check IL is rejected");
   LanCampaignConfirmation.Install(harmony,typeof(string).Assembly,()=>true,diagnostics.Add);
   Require(diagnostics.Count==1&&diagnostics[0].Contains("unavailable"),"incompatible guest UI reports an optional patch failure");
   return 0;
  } catch(Exception error){
   Console.Error.WriteLine(error);
   return 1;
  } finally {
   harmony.UnpatchAll(harmony.Id);
  }
 }
}
