using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace FrosthavenLan {
 public static class LanCampaignConfirmation {
  const string EventCheck="SYNC=EVENT_COMPLETE";
  internal const string DistributionCheck="SYNC=DISTRIBUTION_COMPLETE";
  const string EventDistributionCheck="SYNC=EVENT_DISTRIBUTION_COMPLETE";
  internal const long QueueFallbackStepMs=350;
  internal static Func<long> NowMs=()=>unchecked((long)(Stopwatch.GetTimestamp()*(1000.0/Stopwatch.Frequency)));
  static Binding active;

  internal static bool IsConfirmation(string id){
   return id==EventCheck||id==DistributionCheck||id==EventDistributionCheck;
  }

  sealed class Prompt {
   internal readonly MethodInfo ShowModule, Confirm;
   internal readonly FieldInfo ReadyCheckPassed;
   internal readonly string Check;

   internal Prompt(Type state,string module,string check){
    ShowModule=Method(state,module);
    Confirm=Method(state,"SyncAndDone");
    Check=check;
    if(check!=EventCheck)ReadyCheckPassed=Field(state,"_readyCheckPassed");
   }

   internal bool WasReset(object state){
    return ReadyCheckPassed!=null&&!(bool)ReadyCheckPassed.GetValue(state);
   }
  }

  internal sealed class Selection {
   internal bool Suggested, Attempted, Automatic, Pressing;
   internal long? QueueStartMs;

   public Selection(){}

   internal void Manual(){
    Attempted=true;
    Automatic=false;
    QueueStartMs=null;
   }

   internal void AutoClick(Action click){
    Attempted=Automatic=Pressing=true;
    QueueStartMs=null;
    try { click(); }
    finally { Pressing=false; }
   }
  }

  sealed class Binding {
   internal readonly Func<bool> IsLanGuest;
   internal readonly Action<string> Diagnostic;
   internal readonly ConditionalWeakTable<object,Selection> Selections=new ConditionalWeakTable<object,Selection>();
   internal readonly Dictionary<Type,Prompt> Prompts=new Dictionary<Type,Prompt>();
   internal readonly MethodInfo Tick, View, Choreographer, Modal, Base, Solo, Leader, Player, PlayerID, GameState;
   internal readonly MethodInfo Refresh, Execute, OptionSelected, EventService, IsSuggested, EventData, DistributionData;
   internal readonly MethodInfo IsActive, IsInteractable, SetInteractable, OnClick, Click, Components, CellData, CellHasAction;
   internal readonly FieldInfo ActiveID, Players, PartyLeaderID, PlayerEntryID, Ready, Participant, EventDone, Options, Buttons, Proceed, OptionID, Done, Cancel;
   internal readonly FieldInfo DistributionDone, DistributionCancel, CellEnabled, CellEmpty, CellDone, CellChange;
   internal readonly Type Cell;
   internal readonly MethodInfo Client;
   internal readonly FieldInfo Pending,Queued;

   internal Binding(Assembly game,Func<bool> isLanGuest,Action<string> diagnostic){
    IsLanGuest=isLanGuest;
    Diagnostic=diagnostic;
    var view=game.GetType("FHGUI.FHMapView",true);
    var state=game.GetType("FHGUI.FHMapViewState",true);
    var encounter=game.GetType("FHGUI.States.EventViewState",true);
    var distribution=game.GetType("FHGUI.States.DistributionViewState",true);
    var eventDistribution=game.GetType("FHGUI.States.EventDistributionViewState",true);
    Prompts.Add(encounter,new Prompt(encounter,"get_EventModalModule",EventCheck));
    Prompts.Add(distribution,new Prompt(distribution,"get_DistributionModule",DistributionCheck));
    Prompts.Add(eventDistribution,new Prompt(eventDistribution,"get_DistributionModule",EventDistributionCheck));
    Tick=Method(view,"LateUpdate");
    View=Method(state,"get_View");
    Choreographer=Method(state,"get_Choreographer");
    Client=Method(Choreographer.ReturnType,"get_GameClient");
    Pending=Field(Client.ReturnType,"_pendingCommands");
    Queued=Field(Client.ReturnType,"_queuedCommands");
    Modal=Method(view,"get_CurrentModalState");
    Base=Method(view,"get_CurrentState");
    Solo=Method(view,"get_IsSoloGame");
    Leader=Method(view,"get_IsPartyLeader");
    Player=Method(view,"get_Player");
    PlayerID=Method(view,"get_PlayerID");
    GameState=Method(view,"get_MultiplayerGameState");
    ActiveID=Field(GameState.ReturnType,"ReadyCheckID");
    Players=Field(GameState.ReturnType,"Players");
    PartyLeaderID=Field(GameState.ReturnType,"PartyLeaderID");
    PlayerEntryID=Field(Player.ReturnType,"ID");
    Ready=Field(Player.ReturnType,"Ready");
    Participant=Field(Player.ReturnType,"IsParticipant");
    Refresh=Method(view,"RefreshView",typeof(bool));
    Execute=Method(Choreographer.ReturnType,"ExecuteCommand",typeof(string),typeof(object[]));
    OptionSelected=Method(encounter,"OnOptionSelected",typeof(int));
    EventService=Method(encounter,"get_EventsService");
    IsSuggested=Method(EventService.ReturnType,"IsOptionSuggested",typeof(int));
    var eventModule=Prompts[encounter].ShowModule.ReturnType;
    EventData=Method(eventModule,"get_Data");
    EventDone=Field(eventModule,"OnDone");
    Options=Field(EventData.ReturnType,"Options");
    OptionID=Field(Options.FieldType.GetGenericArguments()[0],"ID");
    Buttons=Field(eventModule,"m_Buttons");
    Proceed=Field(eventModule,"m_ProceedButton");

    var distributionModule=Prompts[distribution].ShowModule.ReturnType;
    DistributionData=Method(distributionModule,"get_Data");
    DistributionDone=Field(DistributionData.ReturnType,"OnDone");
    DistributionCancel=Field(DistributionData.ReturnType,"OnCancel");
    Done=Field(distributionModule,"DoneButton");
    Cancel=Field(distributionModule,"CancelButton");
    Components=Method(distributionModule,"GetComponentsInChildren",typeof(Type),typeof(bool));
    Cell=game.GetType("FHGUI.Modules.UIDistributionCell",true);
    CellHasAction=Method(Cell,"HasAnyValidAction");
    CellData=Method(Cell,"get_Data");
    CellEnabled=Field(CellData.ReturnType,"Enabled");
    CellEmpty=Field(CellData.ReturnType,"IsEmpty");
    CellDone=Field(CellData.ReturnType,"IsDone");
    CellChange=Field(CellData.ReturnType,"OnChange");

    var button=Proceed.FieldType;
    IsActive=Method(button,"IsActive");
    IsInteractable=Method(button,"IsInteractable");
    SetInteractable=Method(button,"set_interactable",typeof(bool));
    OnClick=Method(button,"get_onClick");
    Click=Method(OnClick.ReturnType,"Invoke");
   }

   internal bool TryGuest(object view,out object player){
    player=null;
    if(view==null||!IsLanGuest()||(bool)Solo.Invoke(view,null)||(bool)Leader.Invoke(view,null))return false;
    player=Player.Invoke(view,null);
    return player!=null;
   }

   internal object VisibleState(object view){
    return Modal.Invoke(view,null)??Base.Invoke(view,null);
   }

   internal string ActiveCheck(object view){
    var state=GameState.Invoke(view,null);
    return state==null?null:(string)ActiveID.GetValue(state);
   }

   internal bool CanClick(object button){
    return button!=null&&(bool)IsActive.Invoke(button,null)&&(bool)IsInteractable.Invoke(button,null);
   }

   // Pending commands are replayed against incoming host state. Do not put
   // a new sync point or an undo behind an unacknowledged confirmation.
   internal bool Busy(object state){
    var client=Client.Invoke(Choreographer.Invoke(state,null),null);
    return client==null||((ICollection)Pending.GetValue(client)).Count!=0||
     ((ICollection)Queued.GetValue(client)).Count!=0;
   }

   internal void Press(object button){
    Click.Invoke(OnClick.Invoke(button,null),null);
   }

   internal bool ReadyForTurn(object view,string expectedCheck,string activeCheck,Selection selection){
    var state=GameState.Invoke(view,null);
    var players=state==null?null:(IEnumerable)Players.GetValue(state);
    if(players==null)return true;
    var localId=PlayerID.Invoke(view,null);
    var leaderId=PartyLeaderID.GetValue(state);
    int rank=0;
    bool earlierUnready=false;
    foreach(var entry in players){
     if(entry==null)continue;
     var id=PlayerEntryID.GetValue(entry);
     if(Equals(id,localId))break;
     if(leaderId!=null&&Equals(leaderId,id))continue;
     if(!(bool)Participant.GetValue(entry))continue;
     rank++;
     if(activeCheck!=expectedCheck||!(bool)Ready.GetValue(entry))earlierUnready=true;
    }
    if(rank==0||!earlierUnready){
     selection.QueueStartMs=null;
     return true;
    }
    long now=NowMs();
    if(!selection.QueueStartMs.HasValue)selection.QueueStartMs=now;
    return now-selection.QueueStartMs.Value>=rank*QueueFallbackStepMs;
   }

   internal bool HasDistributionChoices(object module){
    foreach(var cell in (IEnumerable)Components.Invoke(module,new object[]{Cell,false})){
     var data=CellData.Invoke(cell,null);
     if((bool)CellEnabled.GetValue(data)&&!(bool)CellEmpty.GetValue(data)&&!(bool)CellDone.GetValue(data)&&
        CellChange.GetValue(data)!=null&&(bool)CellHasAction.Invoke(cell,null))return true;
    }
    return false;
   }
  }

  static MethodInfo Method(Type type,string name,params Type[] parameters){
   var method=AccessTools.Method(type,name,parameters);
   if(method==null||method.IsStatic)throw new MissingMethodException(type.FullName,name);
   return method;
  }

  static FieldInfo Field(Type type,string name){
   var field=AccessTools.Field(type,name);
   if(field==null||field.IsStatic)throw new MissingFieldException(type.FullName,name);
   return field;
  }

  internal static void Install(Harmony harmony,Assembly game,Func<bool> isLanGuest,Action<string> diagnostic){
   active=null;
   try {
    var binding=new Binding(game,isLanGuest,diagnostic);
    foreach(var prompt in binding.Prompts.Values)
     harmony.Patch(prompt.Confirm,prefix:new HarmonyMethod(typeof(LanCampaignConfirmation),"BeforeConfirm"));
    harmony.Patch(binding.OptionSelected,prefix:new HarmonyMethod(typeof(LanCampaignConfirmation),"BeforeOptionSelected"));
    harmony.Patch(binding.Tick,postfix:new HarmonyMethod(typeof(LanCampaignConfirmation),"AfterViewUpdate"));
    active=binding;
   } catch(Exception error){
    diagnostic("Automatic campaign confirmation unavailable: "+error);
   }
  }

  static bool BoundTo(object action,object state,MethodInfo method){
   var callback=action as Delegate;
   return callback!=null&&ReferenceEquals(callback.Target,state)&&Equals(callback.Method,method);
  }

  public static void AfterViewUpdate(object __instance){
   var binding=active;
   if(binding==null)return;
   try {
    object player;
    if(!binding.TryGuest(__instance,out player))return;
    var state=binding.VisibleState(__instance);
    Prompt prompt;
    if(state==null||!binding.Prompts.TryGetValue(state.GetType(),out prompt))return;
    var module=prompt.ShowModule.Invoke(state,null);
    if(module==null)return;
    var selection=binding.Selections.GetOrCreateValue(state);
    var activeCheck=binding.ActiveCheck(__instance);
    bool ready=(bool)binding.Ready.GetValue(player);
    if(!String.IsNullOrEmpty(activeCheck)&&activeCheck!=prompt.Check)return;
    if(binding.Busy(state)){
     selection.QueueStartMs=null;
     return;
    }

    // A distribution edit can cancel the native check and the host can restart
    // it before this client renders. The local flag distinguishes that reset
    // from a successful finish while retaining the client's selection intent.
    bool restore=selection.Automatic&&!ready&&prompt.WasReset(state);
    bool autoClick=!selection.Pressing&&(!selection.Attempted||restore);

    object button;
    if(prompt.Check==EventCheck){
     var data=binding.EventData.Invoke(module,null);
     if(data==null)return;
     var options=(IList)binding.Options.GetValue(data);
     if(options==null)return;
     if(options.Count!=0){
      if(options.Count==1&&!selection.Suggested&&String.IsNullOrEmpty(activeCheck)){
       var buttons=(IList)binding.Buttons.GetValue(module);
       if(buttons!=null&&buttons.Count>0&&binding.CanClick(buttons[0])){
        int id=unchecked((int)(uint)binding.OptionID.GetValue(options[0]));
        selection.Suggested=true;
        if(!(bool)binding.IsSuggested.Invoke(binding.EventService.Invoke(state,null),new object[]{id}))binding.Press(buttons[0]);
       }
      }
      return;
     }
     if(!BoundTo(binding.EventDone.GetValue(module),state,prompt.Confirm))return;
     button=binding.Proceed.GetValue(module);
    } else {
     var data=binding.DistributionData.Invoke(module,null);
     if(data==null||!BoundTo(binding.DistributionDone.GetValue(data),state,prompt.Confirm))return;
     var cancel=binding.Cancel.GetValue(module);
     if(binding.DistributionCancel.GetValue(data)!=null&&binding.CanClick(cancel))return;
     if(autoClick&&binding.HasDistributionChoices(module)){
      selection.QueueStartMs=null;
      return;
     }
     button=binding.Done.GetValue(module);
    }

    if(button==null||!(bool)binding.IsActive.Invoke(button,null)){
     selection.QueueStartMs=null;
     return;
    }
    if(selection.Automatic&&ready&&activeCheck==prompt.Check){
     // The stock ready UI disables Done. Keep the same button available to undo
     // an automatic selection until the party leader completes the check.
     if(!(bool)binding.IsInteractable.Invoke(button,null))binding.SetInteractable.Invoke(button,new object[]{true});
    } else if(!selection.Attempted&&ready){
     selection.Manual();
    } else if(autoClick&&binding.CanClick(button)){
     // Stagger guests behind preceding guests so the host's ActionProcessor
     // does not accumulate simultaneous commands and trigger its 1s backoff.
     if(binding.ReadyForTurn(__instance,prompt.Check,activeCheck,selection))
      selection.AutoClick(()=>binding.Press(button));
    } else {
     selection.QueueStartMs=null;
    }
   } catch(Exception error){
    active=null;
    binding.Diagnostic("Automatic campaign confirmation disabled: "+error);
   }
  }

  public static bool BeforeConfirm(object __instance){
   var binding=active;
   if(binding==null)return true;
   bool cancel=false;
   try {
    var view=binding.View.Invoke(__instance,null);
    object player;
    if(!binding.TryGuest(view,out player))return true;
    var selection=binding.Selections.GetOrCreateValue(__instance);
    if(selection.Pressing)return true;
    var prompt=binding.Prompts[__instance.GetType()];
    if(selection.Automatic){
     if(!ReferenceEquals(binding.VisibleState(view),__instance))return false;
     if(binding.Busy(__instance))return false;
     var activeCheck=binding.ActiveCheck(view);
     if(!String.IsNullOrEmpty(activeCheck)&&activeCheck!=prompt.Check)return false;
     if(!(bool)binding.Ready.GetValue(player)){
      if(prompt.WasReset(__instance))selection.Manual();
      return false;
     }
     if(activeCheck!=prompt.Check)return false;
     cancel=true;
    }
    selection.Manual();
    if(!cancel)return true;
    if(prompt.ReadyCheckPassed!=null)prompt.ReadyCheckPassed.SetValue(__instance,false);
    // Use the same command as the button's SetReady(true), with false for this player.
    binding.Execute.Invoke(binding.Choreographer.Invoke(__instance,null),new object[]{
     "SetReady",new object[]{binding.PlayerID.Invoke(view,null),false}
    });
    binding.Refresh.Invoke(view,new object[]{false});
   } catch(Exception error){
    active=null;
    binding.Diagnostic("Automatic campaign confirmation disabled: "+error);
   }
   return !cancel;
  }

  public static void BeforeOptionSelected(object __instance){
   var binding=active;
   if(binding==null)return;
   binding.Selections.GetOrCreateValue(__instance).Suggested=true;
  }
 }
}
