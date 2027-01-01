using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FrosthavenLan;
using HarmonyLib;
using ScenarioRuleLibrary;

namespace ScenarioRuleLibrary {
 public class CActor { public object Owner; public bool Local; }
 public class CPlayerActor:CActor {
  public CardsHandUI Hand=new CardsHandUI();
 }
 public static class PhaseManager { public static bool IsInCardsSelectionPhase {get;set;} }
}
public static class FFSNetwork {
 public static bool IsUnderMyControl(CActor a){return a.Local;}
 public static object GetControllingPlayer(CActor a){return a.Owner;}
}
public class Singleton<T> where T:new(){
 public static T InstanceFast {get;set;}
 static Singleton(){InstanceFast=new T();}
}
public class UIReadyToggle:Singleton<UIReadyToggle> {
 public List<object> PlayersReady {get;set;}
 public UIReadyToggle(){PlayersReady=new List<object>();}
}
public class AbilityCardUI {
 public bool IsLongRest {get;set;}
 public Card AbilityCard {get;set;}
 public AbilityCardUI(){AbilityCard=new Card();}
}
public class Card {}
public class Anchor {
 public Anchor Parent;
 public void SetParent(Anchor value){Parent=value;}
}
public class ActorStatPanel:Singleton<ActorStatPanel>{
 readonly Anchor slot=new Anchor();
 public Anchor PlayerCardsAnchor {get{return slot;}}
}
public class CardsHandUI {
 public List<AbilityCardUI> SelectedCards {get;set;}
 public List<Card> Round=new List<Card>(),Previous=new List<Card>(),Visible=new List<Card>();
 public List<AbilityCardUI> All=new List<AbilityCardUI>();
 public CardsHandUI(){
  All.AddRange(new[]{new AbilityCardUI(),new AbilityCardUI(),new AbilityCardUI()});
  SelectedCards=All.GetRange(0,2);
  Previous.Add(All[2].AbilityCard);
 }
 [MethodImpl(MethodImplOptions.NoInlining)]
 public void PreviewActionCards(Anchor holder){
  foreach(var ui in All)
   if(Round.Contains(ui.AbilityCard)||Previous.Contains(ui.AbilityCard))Visible.Add(ui.AbilityCard);
 }
 [MethodImpl(MethodImplOptions.NoInlining)]
 public void HidePreviewActionCards(){
  foreach(var ui in All)
   if(Round.Contains(ui.AbilityCard)||Previous.Contains(ui.AbilityCard))Visible.Remove(ui.AbilityCard);
 }
}
public class CardsHandManager:Singleton<CardsHandManager> {
 public CardsHandUI previewHand;
 public int Shows;
 public CardsHandUI GetHand(CPlayerActor actor,bool fail){return actor.Hand;}
 public bool IsShowingPlayerHand(CPlayerActor actor){return false;}
 public void Preview(CPlayerActor actor,Anchor holder){
  Shows++;
  previewHand=actor.Hand;
  previewHand.PreviewActionCards(holder);
 }
 public void StopPreview(){
  var old=previewHand;
  previewHand=null;
  if(old!=null)old.HidePreviewActionCards();
 }
}
public class InitiativeTrackPlayerBehaviourExtension {
 public InitiativeTrackPlayerBehaviourExtension Base {get{return this;}}
 public CActor Actor {get;set;}
 public Anchor cardsHighlightHolder=new Anchor();
 public bool isActiveAndEnabled {get;set;}
 [MethodImpl(MethodImplOptions.NoInlining)]
 public void OnAvatarHighlight(bool active){CardsHandManager.InstanceFast.StopPreview();}
}
class LanTeamCardsTests {
 static void Check(bool ok,string name){
  if(!ok)throw new Exception(name);
  Console.WriteLine("PASS: "+name);
 }
 static void Tick(){for(int i=0;i<3;i++)LanTeamCards.Pump();}
 static void Main(){
  bool lan=true;
  var harmony=new Harmony("test.frosthaven.lan.teamcards");
  LanTeamCards.Install(harmony,typeof(CActor).Assembly,()=>lan,message=>{throw new Exception(message);});
  var manager=CardsHandManager.InstanceFast;
  var ready=UIReadyToggle.InstanceFast.PlayersReady;
  var hero=new CPlayerActor{Owner=new object()};
  var other=new CPlayerActor{Owner=new object()};
  var avatar=new InitiativeTrackPlayerBehaviourExtension{Actor=hero,isActiveAndEnabled=true};
  var next=new InitiativeTrackPlayerBehaviourExtension{Actor=other,isActiveAndEnabled=true};
  PhaseManager.IsInCardsSelectionPhase=true;
  ready.Add(other.Owner);
  avatar.OnAvatarHighlight(true);
  Tick();
  Check(manager.Shows==0,"unconfirmed teammate hidden even when another player is ready");
  ready.Add(hero.Owner);
  Tick();
  var cards=hero.Hand;
  Check(cards.Visible.Count==2&&cards.Visible[0]==cards.All[0].AbilityCard&&cards.Visible[1]==cards.All[1].AbilityCard,
   "confirmation during hover displays only the two current selections");
  Tick();
  Check(manager.Shows==1&&cards.Previous.Count==1&&cards.Round.Count==0,"stable preview leaves piles untouched");
  Check(avatar.cardsHighlightHolder.Parent==ActorStatPanel.InstanceFast.PlayerCardsAnchor,"preview uses the stats panel");
  ready.Remove(hero.Owner);
  Tick();
  Check(cards.Visible.Count==0,"cancel clears preview without moving pointer");
  cards.SelectedCards.RemoveAt(0);
  ready.Add(hero.Owner);
  Tick();
  Check(cards.Visible.Count==0,"wait for both replicated cards");
  cards.SelectedCards.Add(cards.All[2]);
  Tick();
  Check(cards.Visible.Count==2&&!cards.Visible.Contains(cards.All[0].AbilityCard),"new pair replaces old selection");
  next.OnAvatarHighlight(true);
  Check(cards.Visible.Count==0&&other.Hand.Visible.Count==2,"switch teammates");
  next.OnAvatarHighlight(false);
  Check(other.Hand.Visible.Count==0,"pointer exit");
  hero.Local=true;
  avatar.OnAvatarHighlight(true);
  Check(manager.previewHand==null,"local hand excluded");
  hero.Local=false;
  lan=false;
  avatar.OnAvatarHighlight(true);
  Check(manager.previewHand==null,"outside LAN excluded");
  lan=true;
  cards.All[1].IsLongRest=true;
  avatar.OnAvatarHighlight(true);
  Check(manager.previewHand==null,"long rest excluded");
  cards.All[1].IsLongRest=false;
  Tick();
  Check(manager.previewHand==cards,"ready pair visible again");
  PhaseManager.IsInCardsSelectionPhase=false;
  Tick();
  Check(manager.previewHand==null&&cards.Visible.Count==0,"phase exit clears cards");
  manager.Preview(hero,new Anchor());
  Check(cards.Visible.Count==1&&cards.Visible[0]==cards.All[2].AbilityCard,"native preview outside selection unchanged");
  manager.StopPreview();
  harmony.UnpatchAll(harmony.Id);
 }
}
