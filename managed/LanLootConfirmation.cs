using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace FrosthavenLan {
 public static class LanLootConfirmation {
  const string DistributionCheck="SYNC=DISTRIBUTION_COMPLETE";
  static Contract active;

  sealed class Contract {
   internal readonly MethodInfo ProcessResult;
   internal readonly Type DistributionState;
   internal readonly FieldInfo View, Change, ChangeType, Clicked, ActiveCheckID, Ready, Participant;
   internal readonly PropertyInfo Modal, Solo, PartyLeader, GameState, LocalPlayer, LocalID, ResultID, SenderID;
   internal readonly Func<bool> IsLanHost;
   internal readonly Action<string> Diagnostic;
   internal readonly object Gain;

   internal Contract(Assembly game,Func<bool> isLanHost,Action<string> diagnostic){
    IsLanHost=isLanHost;
    Diagnostic=diagnostic;
    var choreographer=game.GetType("FHMapChoreographer",true);
    var view=game.GetType("FHGUI.FHMapView",true);
    DistributionState=game.GetType("FHGUI.States.DistributionViewState",true);
    var change=game.GetType("FHGUI.DTO.DistributionChangeDTO",true);
    ProcessResult=AccessTools.DeclaredMethod(choreographer,"ProcessGameResult");
    var parameters=ProcessResult==null?null:ProcessResult.GetParameters();
    if(ProcessResult==null||ProcessResult.IsStatic||ProcessResult.ReturnType!=typeof(void)||
       parameters.Length!=2||parameters[0].ParameterType.FullName!="FHRL.MultiplayerGameController+Result"||
       parameters[1].ParameterType!=typeof(bool))
     throw new NotSupportedException("Unsupported campaign result handler signature");
    var result=parameters[0].ParameterType;
    View=RequireField(choreographer,"View",view);
    Modal=RequireProperty(view,"CurrentModalState");
    if(!Modal.PropertyType.IsAssignableFrom(DistributionState))
     throw new NotSupportedException("Unsupported campaign modal state type");
    Solo=RequireProperty(view,"IsSoloGame",typeof(bool));
    PartyLeader=RequireProperty(view,"IsPartyLeader",typeof(bool));
    GameState=RequireProperty(view,"MultiplayerGameState");
    ActiveCheckID=RequireField(GameState.PropertyType,"ReadyCheckID",typeof(string));
    LocalPlayer=RequireProperty(view,"Player");
    if(LocalPlayer.PropertyType.IsValueType)
     throw new NotSupportedException("Expected a reference type for the campaign player");
    Ready=RequireField(LocalPlayer.PropertyType,"Ready",typeof(bool));
    Participant=RequireField(LocalPlayer.PropertyType,"IsParticipant",typeof(bool));
    LocalID=RequireProperty(view,"PlayerID");
    ResultID=RequireProperty(result,"ReadyCheckID",typeof(string));
    SenderID=RequireProperty(result,"PlayerID",LocalID.PropertyType);
    Change=RequireField(DistributionState,"_change",change);
    ChangeType=RequireField(change,"ChangeType");
    Gain=Enum.Parse(ChangeType.FieldType,"Gain");
    Clicked=RequireField(DistributionState,"_readyCheckPassed",typeof(bool));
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
    harmony.Patch(contract.ProcessResult,transpiler:new HarmonyMethod(typeof(LanLootConfirmation),"RequireHostReady"));
   } catch(Exception error){
    active=null;
    diagnostic("Host-only loot confirmation unavailable; using the original ready check: "+error);
   }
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
   code.InsertRange(branch,new[]{loadChoreographer,new CodeInstruction(OpCodes.Ldarg_1),
    new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(LanLootConfirmation),"ShouldWait"))});
   return code;
  }

  public static bool ShouldWait(object unreadyPlayer,object choreographer,object result){
   var contract=active;
   bool original=unreadyPlayer!=null;
   if(contract==null)return original;
   try {
    var view=contract.View.GetValue(choreographer);
    if(view==null)return original;
    var state=contract.GameState.GetValue(view,null);
    if(state==null||!Equals(contract.ActiveCheckID.GetValue(state),DistributionCheck)||!contract.IsLanHost()||
       (bool)contract.Solo.GetValue(view,null)||!(bool)contract.PartyLeader.GetValue(view,null))return original;
    var modal=contract.Modal.GetValue(view,null);
    if(!contract.DistributionState.IsInstanceOfType(modal))return original;
    var change=contract.Change.GetValue(modal);
    if(change==null||!Equals(contract.ChangeType.GetValue(change),contract.Gain))return original;

    if(!Equals(contract.ResultID.GetValue(result,null),DistributionCheck)||
       !Equals(contract.SenderID.GetValue(result,null),contract.LocalID.GetValue(view,null))||
       !(bool)contract.Clicked.GetValue(modal))return true;
    var host=contract.LocalPlayer.GetValue(view,null);
    return host==null||!(bool)contract.Ready.GetValue(host);
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Host-only loot confirmation disabled; using the original ready check: "+error);
    return original;
   }
  }
 }
}
