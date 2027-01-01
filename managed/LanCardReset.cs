using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;

namespace FrosthavenLan {
 public static partial class LanItemTransfer {
  internal const string ResetCardCommand="Campaign.Character.LanResetCard";

  sealed class EnhancedCard {
   internal int Id;
   internal object Definition;
   internal IList Slots;
   internal bool Shared;
  }

  // Use the native permanent/temporary store and restrict shared records to this class.
  static IEnumerable<EnhancedCard> EnhancedCards(object campaign,object hero){
   var controller=RequireGetter(campaign.GetType(),"EnhancementController").Invoke(campaign,null);
   if(!(bool)RequireGetter(controller.GetType(),"Enabled").Invoke(controller,null))yield break;
   var getter=AccessTools.Method(controller.GetType(),"GetCardModifications",new[]{hero.GetType()});
   var cards=(IList)getter.Invoke(controller,new[]{hero});
   bool shared=!ReferenceEquals(cards,RequireField(hero.GetType(),"CardModifications").GetValue(hero));
   var heroClass=RequireGetter(hero.GetType(),"ClassID").Invoke(hero,null);
   foreach(var card in cards){
    var slots=(IList)RequireField(card.GetType(),"EnhancedSlots").GetValue(card);
    if(slots.Count==0)continue;
    var def=RequireGetter(card.GetType(),"CardDef").Invoke(card,null);
    if(def==null||!Equals(heroClass,RequireField(def.GetType(),"ClassID").GetValue(def)))continue;
    var id=RequireGetter(card.GetType(),"CardID").Invoke(card,null);
    yield return new EnhancedCard{Id=Convert.ToInt32(RequireField(id.GetType(),"ID").GetValue(id)),
     Definition=def,Slots=slots,Shared=shared};
   }
  }

  static object ExecuteCardReset(Contract c,object mp,object command){
   var player=InvokeUnwrapped(c.CommandPlayerIdGetter,command);
   InvokeUnwrapped(c.IsValidPlayer,mp,player);
   var campaign=InvokeUnwrapped(c.MpCampaignControllerGetter,mp);
   var state=InvokeUnwrapped(c.CampaignStateGetter,campaign);
   if(!IsInOutpost(c,state))throw c.CreateMultiplayerException("Card reset requires outpost downtime");
   var repo=InvokeUnwrapped(c.MpDefRepoGetter,mp);
   var id=InvokeUnwrapped(c.CommandGetData,command,repo,c.CharacterIdType,0);
   var hero=FindCharacter(c,state,id);
   if(hero==null||Convert.ToInt32(c.CharPartyState.GetValue(hero))!=c.PartyInParty)
    throw c.CreateMultiplayerException("Select a party character");
   VerifyPlayerAuthority(c,mp,player,hero,id);
   var cardId=InvokeUnwrapped(c.CommandGetData,command,repo,typeof(int),1);
   var count=InvokeUnwrapped(c.CommandGetData,command,repo,typeof(int),2);
   foreach(var card in EnhancedCards(campaign,hero)){
    if(!Equals(card.Id,cardId)||!Equals(card.Slots.Count,count))continue;
    object result;
    InvokeUnwrapped(c.CampaignBeginResult,campaign);
    try {card.Slots.Clear();}
    finally {result=InvokeUnwrapped(c.CampaignEndResult,campaign);}
    var response=c.MpResultCtor.Invoke(new[]{result,player});
    InvokeUnwrapped(c.PostProcessCampaignCommand,mp,result,command);
    return response;
   }
   throw c.CreateMultiplayerException("Card enhancements unavailable or changed");
  }

  internal static void ShowCardReset(object view,object choreographer){
   var c=active;
   if(c==null||!c.IsEnabled()||view==null||choreographer==null)return;
   var currentState=RequireGetter(view.GetType(),"CurrentState").Invoke(view,null);
   if(currentState==null||currentState.GetType().FullName!="FHGUI.States.EnhancerViewState")return;
   if(c.ViewCurrentModalGetter!=null&&c.ViewCurrentModalGetter.Invoke(view,null)!=null)return;
   var campaign=c.ViewGameControllerGetter.Invoke(view,null);
   if(campaign==null||!IsInOutpost(c,c.CampaignStateGetter.Invoke(campaign,null)))return;
   var hero=c.ViewSelectedCharGetter.Invoke(view,null);
   if(hero==null||Convert.ToInt32(c.CharPartyState.GetValue(hero))!=c.PartyInParty||!CanControlInView(c,view,hero))return;
   var id=c.CharIdGetter.Invoke(hero,null);
   var entries=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(c.ListItemType));
   bool shared=false;
   foreach(var card in EnhancedCards(campaign,hero)){
    shared=card.Shared;
    var def=card.Definition;
    var key=(string)RequireField(def.GetType(),"NameLocKey").GetValue(def);
    var name=String.IsNullOrEmpty(key)?null:c.TranslateKey(key);
    if(String.IsNullOrEmpty(name)||name==key)name=(string)RequireField(def.GetType(),"Name").GetValue(def);
    var entry=c.ListItemCtor.Invoke(null);
    c.ListItemItem.SetValue(entry,new[]{card.Id,card.Slots.Count});
    c.ListItemText.SetValue(entry,name+"  (#"+card.Id+")  x"+card.Slots.Count);
    c.ListItemEnabled.SetValue(entry,true);
    entries.Add(entry);
   }
   if(entries.Count==0)return;
   var callback=CreateSingleArgDelegate(typeof(Action<>).MakeGenericType(c.ListItemType),selected=>{
    if(selected==null||!entries.Contains(selected)||!c.IsEnabled())return;
    var current=c.ViewSelectedCharGetter.Invoke(view,null);
    if(current==null||!Equals(id,c.CharIdGetter.Invoke(current,null))||!CanControlInView(c,view,current))return;
    var data=(int[])c.ListItemItem.GetValue(selected);
    c.ChoreographerExecuteCommand.Invoke(choreographer,new object[]{ResetCardCommand,new object[]{id,data[0],data[1]}});
   });
   bool zh=ResolveLanguage(c.CurrentLanguage()).StartsWith("zh",StringComparison.Ordinal);
   string scope=shared?(zh?"影响该职业的所有角色。":"Affects all characters of this class.") :
                       (zh?"仅影响当前角色。":"Affects this character only.");
   var modal=c.GenericListModalCtor.Invoke(new object[]{
    zh?"重置卡牌强化":"Reset card enhancements",
    (zh?"清除所选卡牌的全部强化，不退还金币。":"Remove all enhancements on the selected card without refunding gold. ")+scope,
    entries,0,zh?"重置":"Reset",Text(c,TextCancel),callback,true,1
   });
   c.ViewPushState.Invoke(view,new object[]{modal,true});
  }
 }
}
