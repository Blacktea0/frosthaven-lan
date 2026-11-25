using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace FrosthavenLan {
 public static class LanCampaignConfirmation {
  const string EventCheck="SYNC=EVENT_COMPLETE";
  const string DistributionCheck="SYNC=DISTRIBUTION_COMPLETE";
  const string EventDistributionCheck="SYNC=EVENT_DISTRIBUTION_COMPLETE";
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
  }

  internal sealed class Selection {
   internal bool Suggested, Attempted, Automatic;
   bool wasReady;

   public Selection(){}

   internal void Observe(bool ready,string activeCheck,string expected,bool cancelled){
    if(!Automatic)return;
    if(activeCheck==expected&&ready)wasReady=true;
    if(wasReady&&!ready&&String.IsNullOrEmpty(activeCheck)&&cancelled){
     // Only the stock cancellation callback resets the distribution's local flag.
     // A completed check can clear network readiness before the screen closes.
     Attempted=Automatic=wasReady=false;
    }
   }

   internal void Manual(){
    Attempted=true;
    Automatic=wasReady=false;
   }

   internal void AutoClick(Action click){
    Attempted=true;
    click();
    Automatic=true;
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
   internal readonly FieldInfo ActiveID, Ready, EventDone, Options, Buttons, Proceed, OptionID, Done, Cancel;
   internal readonly FieldInfo DistributionDone, DistributionCancel, CellEnabled, CellEmpty, CellDone, CellChange;
   internal readonly Type Cell;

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
    Modal=Method(view,"get_CurrentModalState");
    Base=Method(view,"get_CurrentState");
    Solo=Method(view,"get_IsSoloGame");
    Leader=Method(view,"get_IsPartyLeader");
    Player=Method(view,"get_Player");
    PlayerID=Method(view,"get_PlayerID");
    GameState=Method(view,"get_MultiplayerGameState");
    ActiveID=Field(GameState.ReturnType,"ReadyCheckID");
    Ready=Field(Player.ReturnType,"Ready");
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

   internal void Press(object button){
    Click.Invoke(OnClick.Invoke(button,null),null);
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
    bool cancelled=prompt.ReadyCheckPassed!=null&&!(bool)prompt.ReadyCheckPassed.GetValue(state);
    selection.Observe(ready,activeCheck,prompt.Check,cancelled);
    if(!String.IsNullOrEmpty(activeCheck)&&activeCheck!=prompt.Check)return;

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
     if(!selection.Attempted&&binding.HasDistributionChoices(module))return;
     button=binding.Done.GetValue(module);
    }

    if(button==null||!(bool)binding.IsActive.Invoke(button,null))return;
    if(selection.Automatic&&ready&&activeCheck==prompt.Check){
     // The stock ready UI disables Done. Keep the same button available to undo
     // an automatic selection until the party leader completes the check.
     if(!(bool)binding.IsInteractable.Invoke(button,null))binding.SetInteractable.Invoke(button,new object[]{true});
    } else if(!selection.Attempted&&ready){
     selection.Manual();
    } else if(!selection.Attempted&&binding.CanClick(button)){
     selection.AutoClick(()=>binding.Press(button));
     player=binding.Player.Invoke(__instance,null);
     selection.Observe(player!=null&&(bool)binding.Ready.GetValue(player),binding.ActiveCheck(__instance),prompt.Check,false);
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
    var prompt=binding.Prompts[__instance.GetType()];
    if(selection.Automatic){
     if(!ReferenceEquals(binding.VisibleState(view),__instance)||
        binding.ActiveCheck(view)!=prompt.Check||!(bool)binding.Ready.GetValue(player))return false;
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
