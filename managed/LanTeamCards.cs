using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace FrosthavenLan {
 public static class LanTeamCards {
  static Func<bool> lan;
  static Action<string> log;
  static MethodInfo getBase,actor,active,selection,local,owner,readyToggle,readyPlayers,
   manager,getHand,showing,selected,ability,rest,preview,stop,contains;
  static FieldInfo holder,previewHand;
  static MethodInfo panel,playerAnchor,parent;
  static Type player;
  static object hover,subject,hand,first,second,screen;
  static int ticks;

  static MethodInfo Getter(Type type,string name){
   var getter=AccessTools.PropertyGetter(type,name);
   if(getter==null)throw new MissingMemberException(type.FullName,name);
   return getter;
  }
  static MethodInfo Method(Type type,string name,params Type[] args){
   var method=AccessTools.Method(type,name,args);
   if(method==null)throw new MissingMethodException(type.FullName,name);
   return method;
  }
  internal static void Install(Harmony harmony,Assembly game,Func<bool> isLan,Action<string> diagnostic){
   log=diagnostic;
   try {
    var extension=game.GetType("InitiativeTrackPlayerBehaviourExtension",true);
    getBase=Getter(extension,"Base");
    actor=Getter(getBase.ReturnType,"Actor");
    active=Getter(extension,"isActiveAndEnabled");
    holder=AccessTools.Field(extension,"cardsHighlightHolder");
    var rules=actor.ReturnType.Assembly;
    player=rules.GetType("ScenarioRuleLibrary.CPlayerActor",true);
    var stats=game.GetType("ActorStatPanel",true);
    panel=Getter(stats,"InstanceFast");
    playerAnchor=Getter(stats,"PlayerCardsAnchor");
    parent=Method(holder.FieldType,"SetParent",holder.FieldType);
    selection=Getter(rules.GetType("ScenarioRuleLibrary.PhaseManager",true),"IsInCardsSelectionPhase");
    var network=game.GetType("FFSNetwork",true);
    local=Method(network,"IsUnderMyControl",actor.ReturnType);
    owner=Method(network,"GetControllingPlayer",actor.ReturnType);
    var ready=game.GetType("UIReadyToggle",true);
    readyToggle=Getter(ready,"InstanceFast");
    readyPlayers=Getter(ready,"PlayersReady");
    var hands=game.GetType("CardsHandManager",true);
    manager=Getter(hands,"InstanceFast");
    getHand=Method(hands,"GetHand",player,typeof(bool));
    showing=Method(hands,"IsShowingPlayerHand",player);
    previewHand=AccessTools.Field(hands,"previewHand");
    preview=Method(hands,"Preview",player,holder.FieldType);
    stop=Method(hands,"StopPreview");
    var ui=getHand.ReturnType;
    selected=Getter(ui,"SelectedCards");
    var card=game.GetType("AbilityCardUI",true);
    ability=Getter(card,"AbilityCard");
    rest=Getter(card,"IsLongRest");
    contains=Method(typeof(List<>).MakeGenericType(ability.ReturnType),"Contains",ability.ReturnType);
    if(previewHand.FieldType!=ui)throw new NotSupportedException("Unexpected card preview hand");
    var filter=new HarmonyMethod(typeof(LanTeamCards),"Filter");
    harmony.Patch(Method(ui,"PreviewActionCards",holder.FieldType),transpiler:filter);
    harmony.Patch(AccessTools.DeclaredMethod(ui,"HidePreviewActionCards"),transpiler:filter);
    harmony.Patch(Method(extension,"OnAvatarHighlight",typeof(bool)),
     postfix:new HarmonyMethod(typeof(LanTeamCards),"Highlight"));
    lan=isLan;
   } catch(Exception e){log("Team card preview unavailable: "+e);}
  }

  // The native preview also checks a snapshot from the previous selection.
  // Limit both display and cleanup to the same two cards without editing piles.
  public static IEnumerable<CodeInstruction> Filter(IEnumerable<CodeInstruction> code){
   int hits=0;
   foreach(var op in code){
    if(op.Calls(contains)){
     hits++;
     yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
     op.opcode=OpCodes.Call;
     op.operand=AccessTools.Method(typeof(LanTeamCards),"Include");
    }
    yield return op;
   }
   if(hits!=2)throw new NotSupportedException("Unexpected card preview membership checks");
  }
  public static bool Include(IList pile,object card,object ui){
   return hand!=null&&ui==hand ? card==first||card==second : pile.Contains(card);
  }
  static void Close(){
   try {
    if(hand!=null&&previewHand.GetValue(screen)==hand)stop.Invoke(screen,null);
   } finally {hand=screen=first=second=null;}
  }
  static void Reset(){
   hover=subject=null;
   Close();
  }
  static void Fail(Exception error){
   try {Reset();}catch(Exception cleanup){log("Team preview cleanup: "+cleanup);}
   log("Team card preview: "+error);
  }
  public static void Highlight(object __instance,bool __0){
   if(lan==null)return;
   try {
    if(!__0){if(hover==__instance)Reset();return;}
    Reset();
    if(!(bool)selection.Invoke(null,null)||!lan())return;
    var candidate=actor.Invoke(getBase.Invoke(__instance,null),null);
    if(!player.IsInstanceOfType(candidate)||(bool)local.Invoke(null,new[]{candidate}))return;
    hover=__instance;
    subject=candidate;
    ticks=0;
    Refresh();
   } catch(Exception e){Fail(e);}
  }
  public static void Pump(){
   if(hover==null||++ticks%3!=0)return;
   try {Refresh();}catch(Exception e){Fail(e);}
  }
  static void Refresh(){
   if(!(bool)selection.Invoke(null,null)||!lan()||!(bool)active.Invoke(hover,null)||
      actor.Invoke(getBase.Invoke(hover,null),null)!=subject||(bool)local.Invoke(null,new[]{subject})){
    Reset();return;
   }
   var toggle=readyToggle.Invoke(null,null);
   var controller=owner.Invoke(null,new[]{subject});
   var ready=toggle==null?null:readyPlayers.Invoke(toggle,null) as IList;
   if(controller==null||ready==null||!ready.Contains(controller)){Close();return;}
   var hands=manager.Invoke(null,null);
   var anchor=holder.GetValue(hover);
   if(hands==null||anchor==null||(bool)showing.Invoke(hands,new[]{subject})){Close();return;}
   var target=getHand.Invoke(hands,new object[]{subject,false});
   var pair=target==null?null:selected.Invoke(target,null) as IList;
   if(pair==null||pair.Count!=2||pair[0]==null||pair[1]==null||
      (bool)rest.Invoke(pair[0],null)||(bool)rest.Invoke(pair[1],null)){Close();return;}
   var a=ability.Invoke(pair[0],null);
   var b=ability.Invoke(pair[1],null);
   if(a==null||b==null||a==b){Close();return;}
   if(hand==target&&first==a&&second==b&&previewHand.GetValue(hands)==target)return;
   Close();
   if(previewHand.GetValue(hands)!=null)return;
   // Match the native avatar preview layout before displaying the hand.
   var stats=panel.Invoke(null,null);
   var slot=stats==null?null:playerAnchor.Invoke(stats,null);
   if(slot!=null)parent.Invoke(anchor,new[]{slot});
   screen=hands;hand=target;first=a;second=b;
   preview.Invoke(hands,new[]{subject,anchor});
   if(previewHand.GetValue(hands)!=hand)Close();
  }
 }
}
