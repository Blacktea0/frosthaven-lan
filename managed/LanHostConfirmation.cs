using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace FrosthavenLan {
 public static class LanHostConfirmation {
  static Contract active;

  sealed class Contract {
   internal readonly MethodInfo ProcessResult;
   internal readonly FieldInfo View, ActiveCheckID, Ready, Participant;
   internal readonly PropertyInfo GameState, LocalPlayer;
   internal readonly Func<bool> IsLanHost;
   internal readonly Action<string> Diagnostic;

   internal Contract(Assembly game,Func<bool> isLanHost,Action<string> diagnostic){
    IsLanHost=isLanHost;
    Diagnostic=diagnostic;
    var choreographer=game.GetType("FHMapChoreographer",true);
    var view=game.GetType("FHGUI.FHMapView",true);
    ProcessResult=AccessTools.DeclaredMethod(choreographer,"ProcessGameResult");
    var parameters=ProcessResult==null?null:ProcessResult.GetParameters();
    if(ProcessResult==null||ProcessResult.IsStatic||ProcessResult.ReturnType!=typeof(void)||
       parameters.Length!=2||parameters[0].ParameterType.FullName!="FHRL.MultiplayerGameController+Result"||
       parameters[1].ParameterType!=typeof(bool))
     throw new NotSupportedException("Unsupported campaign result handler signature");
    View=RequireField(choreographer,"View",view);
    GameState=RequireProperty(view,"MultiplayerGameState");
    ActiveCheckID=RequireField(GameState.PropertyType,"ReadyCheckID",typeof(string));
    LocalPlayer=RequireProperty(view,"Player");
    if(LocalPlayer.PropertyType.IsValueType)
     throw new NotSupportedException("Expected a reference type for the campaign player");
    Ready=RequireField(LocalPlayer.PropertyType,"Ready",typeof(bool));
    Participant=RequireField(LocalPlayer.PropertyType,"IsParticipant",typeof(bool));
   }
  }

  static FieldInfo RequireField(Type owner,string name,Type type=null){
   var field=AccessTools.DeclaredField(owner,name);
   if(field==null||field.IsStatic||(type!=null&&field.FieldType!=type))
    throw new NotSupportedException("Unsupported instance field: "+owner.FullName+"."+name);
   return field;
  }

  static PropertyInfo RequireProperty(Type owner,string name,Type type=null){
   var property=AccessTools.DeclaredProperty(owner,name);
   var getter=property==null?null:property.GetGetMethod(true);
   if(getter==null||getter.IsStatic||getter.GetParameters().Length!=0||
      (type!=null&&property.PropertyType!=type))
    throw new NotSupportedException("Unsupported instance getter: "+owner.FullName+"."+name);
   return property;
  }

  internal static void Install(Harmony harmony,Assembly game,Func<bool> isLanHost,Action<string> diagnostic){
   active=null;
   try {
    var contract=new Contract(game,isLanHost,diagnostic);
    FindWaitBranch(PatchProcessor.GetOriginalInstructions(contract.ProcessResult),contract);
    active=contract;
    harmony.Patch(contract.ProcessResult,transpiler:new HarmonyMethod(typeof(LanHostConfirmation),"RequireHostReady"));
    InstallRecovery(harmony,contract);
   } catch(Exception error){
    active=null;
    diagnostic("Campaign host ready check unavailable; using the original ready check: "+error);
   }
  }

  // A delayed guest StartReadyCheck can arrive after the distribution was
  // resolved. Only watch the same host view after a real completion result.
  sealed class Recovery {
   internal readonly MethodInfo Action,Check,Owned,Execute,PlayerID,Leader;
   internal readonly object Finished;
   internal object Host;
   internal long CompletedAt;
   internal long? OrphanSince;
   internal Recovery(Contract contract){
    var result=contract.ProcessResult.GetParameters()[0].ParameterType;
    var view=contract.View.FieldType;
    Action=RequireProperty(result,"Action").GetGetMethod(true);
    Finished=Enum.Parse(Action.ReturnType,"AllPlayersReady");
    Check=RequireProperty(result,"ReadyCheckID",typeof(string)).GetGetMethod(true);
    Leader=RequireProperty(view,"IsPartyLeader",typeof(bool)).GetGetMethod(true);
    PlayerID=RequireProperty(view,"PlayerID").GetGetMethod(true);
    Owned=AccessTools.Method(view,"IsReadyCheckOwnedByVisibleState",new[]{typeof(string)});
    Execute=AccessTools.Method(contract.ProcessResult.DeclaringType,"ExecuteCommand",new[]{typeof(string),typeof(object[])});
    if(Owned==null||Owned.ReturnType!=typeof(bool)||Execute==null)throw new MissingMethodException("Distribution recovery");
   }
  }
  static Recovery recovery;
  static void InstallRecovery(Harmony harmony,Contract contract){
   recovery=null;
   try {
    var binding=new Recovery(contract);
    harmony.Patch(contract.ProcessResult,postfix:new HarmonyMethod(typeof(LanHostConfirmation),"AfterResult"));
    harmony.Patch(AccessTools.Method(contract.View.FieldType,"LateUpdate",Type.EmptyTypes),
     postfix:new HarmonyMethod(typeof(LanHostConfirmation),"CheckDistribution"));
    recovery=binding;
   } catch(Exception error){contract.Diagnostic("Distribution recovery unavailable: "+error);}
  }
  public static void AfterResult(object __instance,object __0){
   var r=recovery;
   if(active==null||r==null||__0==null)return;
   try {
    if(!Equals(r.Action.Invoke(__0,null),r.Finished))return;
    r.Host=null;
    if(!Equals(r.Check.Invoke(__0,null),LanCampaignConfirmation.DistributionCheck)||!active.IsLanHost())return;
    r.Host=__instance;
    r.CompletedAt=LanCampaignConfirmation.NowMs();
    r.OrphanSince=null;
   } catch(Exception error){recovery=null;active.Diagnostic("Distribution result tracking disabled: "+error);}
  }
  public static void CheckDistribution(object __instance){
   var r=recovery;
   if(active==null||r==null||r.Host==null)return;
   try {
    long now=LanCampaignConfirmation.NowMs();
    if(now-r.CompletedAt>60000||active.View.GetValue(r.Host)!=__instance||
       !active.IsLanHost()||!(bool)r.Leader.Invoke(__instance,null)){r.Host=null;return;}
    var state=active.GameState.GetValue(__instance,null);
    var id=state==null?null:(string)active.ActiveCheckID.GetValue(state);
    if(String.IsNullOrEmpty(id)){r.OrphanSince=null;return;}
    var leader=active.LocalPlayer.GetValue(__instance,null);
    if(id!=LanCampaignConfirmation.DistributionCheck||leader==null||(bool)active.Ready.GetValue(leader)||
       (bool)r.Owned.Invoke(__instance,new object[]{id})){
     r.Host=null;return;
    }
    if(!r.OrphanSince.HasValue)r.OrphanSince=now;
    if(now-r.OrphanSince.Value<3000)return;
    var host=r.Host;
    r.Host=null;
    // Match the native CancelOrphanedReadyCheck command. Never finish an
    // allocation or mark a participant ready on their behalf.
    r.Execute.Invoke(host,new object[]{"CancelReadyCheck",new[]{r.PlayerID.Invoke(__instance,null)}});
   } catch(Exception error){recovery=null;active.Diagnostic("Distribution recovery disabled: "+error);}
  }

  static int FindWaitBranch(IList<CodeInstruction> code,Contract contract){
   var matches=new List<int>();
   for(int i=1;i+2<code.Count;i++){
    var branch=code[i];
    if((branch.opcode!=OpCodes.Brtrue&&branch.opcode!=OpCodes.Brtrue_S)||
       code[i+1].opcode!=OpCodes.Ldarg_0||code[i+2].opcode!=OpCodes.Ldstr||
       !Equals(code[i+2].operand,"FinishReadyCheck")||branch.blocks.Count!=0||!(branch.operand is Label))continue;
    var skip=(Label)branch.operand;
    var finish=code.Skip(i+3).TakeWhile(item=>!item.labels.Contains(skip));
    if(!finish.Any(item=>PatchDiscovery.Calls(item,contract.ProcessResult.DeclaringType.FullName,"ExecuteCommand")))continue;
    var first=code[i-1].operand as MethodInfo;
    if(code[i-1].opcode!=OpCodes.Call||first==null||first.DeclaringType!=typeof(Enumerable)||
       first.Name!="FirstOrDefault"||first.ReturnType!=contract.LocalPlayer.PropertyType||
       first.GetParameters().Length!=2)continue;
    // Verify the game's predicate finds an unready participant before the finish command.
    var predicates=code.Skip(Math.Max(0,i-9)).Take(Math.Min(i,9))
     .Where(item=>item.opcode==OpCodes.Ldftn).Select(item=>item.operand as MethodInfo)
     .Where(method=>method!=null&&method.DeclaringType.DeclaringType==contract.ProcessResult.DeclaringType&&
      method.ReturnType==typeof(bool)&&method.GetParameters().Select(p=>p.ParameterType)
       .SequenceEqual(new[]{contract.LocalPlayer.PropertyType})).ToArray();
    if(predicates.Length!=1)continue;
    var predicate=PatchDiscovery.Read(predicates[0]);
    if(predicate.Any(item=>item.opcode==OpCodes.Ldfld&&Equals(item.operand,contract.Ready))&&
       predicate.Any(item=>item.opcode==OpCodes.Ldfld&&Equals(item.operand,contract.Participant)))matches.Add(i);
   }
   if(matches.Count!=1)
    throw new NotSupportedException("Expected one campaign ready-check finish branch; found "+matches.Count);
   return matches[0];
  }

  public static IEnumerable<CodeInstruction> RequireHostReady(IEnumerable<CodeInstruction> instructions){
   var code=instructions.ToList();
   int branch=FindWaitBranch(code,active);
   // Consume the stock unready-player reference and leave a Boolean for its original branch.
   // The original leader guard, finish command and result processing all run as before.
   var loadChoreographer=new CodeInstruction(OpCodes.Ldarg_0);
   loadChoreographer.labels.AddRange(code[branch].labels);
   code[branch].labels.Clear();
   code.InsertRange(branch,new[]{loadChoreographer,
    new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(LanHostConfirmation),"ShouldWait"))});
   return code;
  }

  public static bool ShouldWait(object unreadyPlayer,object choreographer){
   var contract=active;
   // Preserve the stock participant check. A host without an assigned character
   // must still confirm before an automatically readied guest can advance.
   if(unreadyPlayer!=null)return true;
   if(contract==null)return false;
   try {
    if(!contract.IsLanHost())return false;
    var view=contract.View.GetValue(choreographer);
    if(view==null)return false;
    var state=contract.GameState.GetValue(view,null);
    if(state==null||!LanCampaignConfirmation.IsConfirmation((string)contract.ActiveCheckID.GetValue(state)))return false;
    var host=contract.LocalPlayer.GetValue(view,null);
    return host==null||!(bool)contract.Ready.GetValue(host);
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Campaign host ready check disabled; using the original ready check: "+error);
    return false;
   }
  }
 }
}
