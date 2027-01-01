using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace FrosthavenLan {
 public static partial class LanItemTransfer {
  internal const string ResetEnhancementSlotCommand="Campaign.Character.LanResetEnhancementSlot";
  static readonly ConditionalWeakTable<object,object> BoundEnhancementElements=new ConditionalWeakTable<object,object>();

  static readonly Dictionary<string,string[]> ResetCopy=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase){
   {"en",new[]{"Reset Enhancement","Remove the \"{1}\" enhancement from \"{0}\"? Gold will not be refunded. ","This is a permanent enhancement and affects all characters of this class.","This is a temporary enhancement and affects this character only.","Reset"}},
   {"de",new[]{"Verbesserung zurücksetzen","Die Verbesserung „{1}“ von „{0}“ entfernen? Gold wird nicht erstattet. ","Dies ist eine dauerhafte Verbesserung und betrifft alle Charaktere dieser Klasse.","Dies ist eine temporäre Verbesserung und betrifft nur diesen Charakter.","Zurücksetzen"}},
   {"fr",new[]{"Réinitialiser l’amélioration","Retirer l’amélioration « {1} » de « {0} » ? L’or ne sera pas remboursé. ","Il s’agit d’une amélioration permanente qui affecte tous les personnages de cette classe.","Il s’agit d’une amélioration temporaire qui n’affecte que ce personnage.","Réinitialiser"}},
   {"it",new[]{"Ripristina potenziamento","Rimuovere il potenziamento \"{1}\" da \"{0}\"? L’oro non verrà rimborsato. ","Questo è un potenziamento permanente e riguarda tutti i personaggi di questa classe.","Questo è un potenziamento temporaneo e riguarda solo questo personaggio.","Ripristina"}},
   {"es",new[]{"Restablecer mejora","¿Eliminar la mejora \"{1}\" de \"{0}\"? No se reembolsará el oro. ","Esta es una mejora permanente y afecta a todos los personajes de esta clase.","Esta es una mejora temporal y solo afecta a este personaje.","Restablecer"}},
   {"pt",new[]{"Redefinir melhoria","Remover a melhoria \"{1}\" de \"{0}\"? O ouro não será reembolsado. ","Esta é uma melhoria permanente e afeta todos os personagens desta classe.","Esta é uma melhoria temporária e afeta apenas este personagem.","Redefinir"}},
   {"hu",new[]{"Fejlesztés visszaállítása","Eltávolítod a(z) „{1}” fejlesztést a(z) „{0}” kártyáról? Az arany nem jár vissza. ","Ez állandó fejlesztés, amely az osztály minden karakterét érinti.","Ez ideiglenes fejlesztés, amely csak ezt a karaktert érinti.","Visszaállítás"}},
   {"ru",new[]{"Сброс усиления","Удалить усиление «{1}» с карты «{0}»? Золото не возвращается. ","Это постоянное усиление, оно влияет на всех персонажей этого класса.","Это временное усиление, оно влияет только на этого персонажа.","Сбросить"}},
   {"zh-CN",new[]{"重置强化","确定要清除「{0}」上的「{1}」强化吗？此操作不退还金币。","该强化为永久强化，将影响同职业的所有角色。","该强化为临时强化，仅影响当前角色。","重置"}},
   {"zh-TW",new[]{"重置強化","確定要清除「{0}」上的「{1}」強化嗎？此操作不退還金幣。","該強化為永久強化，將影響同職業的所有角色。","該強化為臨時強化，僅影響當前角色。","重置"}},
   {"ja",new[]{"強化をリセット","「{0}」の強化「{1}」を解除しますか？ゴールドは返還されません。","これは永続強化であり、同じクラスの全キャラクターに影響します。","これは一時強化であり、このキャラクターにのみ影響します。","リセット"}},
   {"ko",new[]{"강화 초기화","\"{0}\"의 \"{1}\" 강화를 제거할까요? 골드는 환불되지 않습니다. ","이 강화는 영구 강화이며 같은 직업의 모든 캐릭터에 적용됩니다.","이 강화는 임시 강화이며 현재 캐릭터에게만 적용됩니다.","초기화"}},
  };

  static string ResetText(Contract c,int index){
   string[] table;
   var lang=ResolveLanguage(c.CurrentLanguage());
   if(!ResetCopy.TryGetValue(lang,out table))table=ResetCopy["en"];
   return table[index];
  }

  sealed class MatchedSlot {
   internal IList Slots;
   internal int ListIndex;
   internal int AbilityIndex;
   internal int SlotIndex;
   internal string CardName;
   internal bool Shared;
  }

  static void InstallEnhancementReset(Harmony harmony,Assembly game,Action<string> diagnostic){
   var element=game.GetType("FHGUI.Elements.UICardEnhancementElement",false);
   if(element==null)return;
   try {
    var initCache=AccessTools.DeclaredMethod(element,"InitCache",Type.EmptyTypes);
    if(initCache==null)return;
    harmony.Patch(initCache,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterEnhancementElementInit"));
   } catch(Exception error){ diagnostic("Card enhancement slot reset unavailable: "+error); }
  }

  public static void AfterEnhancementElementInit(object __instance){
   var c=active;
   if(c==null||__instance==null)return;
   try {
    object existing;
    if(BoundEnhancementElements.TryGetValue(__instance,out existing))return;
    var button=RequireField(__instance.GetType(),"m_Button").GetValue(__instance);
    if(button==null)return;
    var onClick=AccessTools.Property(button.GetType(),"onClick");
    if(onClick==null)return;
    var clickEvent=onClick.GetValue(button,null);
    if(clickEvent==null)return;
    var add=clickEvent.GetType().GetMethod("AddListener");
    if(add==null)return;
    var element=__instance;
    var listener=CreateNoArgDelegate(add.GetParameters()[0].ParameterType,()=>{
     try { OnEnhancementSlotClicked(element); }
     catch(Exception error){ c.Diagnostic("Card enhancement reset click failed: "+error); }
    });
    add.Invoke(clickEvent,new object[]{listener});
    BoundEnhancementElements.Add(__instance,listener);
   } catch(Exception error){ c.Diagnostic("Card enhancement element binding failed: "+error); }
  }

  static Delegate CreateNoArgDelegate(Type delegateType,Action handler){
   var invoke=delegateType.GetMethod("Invoke");
   if(invoke==null||invoke.GetParameters().Length!=0||invoke.ReturnType!=typeof(void))
    throw new NotSupportedException("Unsupported no-arg delegate type: "+delegateType.FullName);
   var call=Expression.Call(Expression.Constant(handler),typeof(Action).GetMethod("Invoke"));
   return Expression.Lambda(delegateType,call).Compile();
  }

  static void OnEnhancementSlotClicked(object element){
   var c=active;
   if(c==null||!c.IsEnabled()||element==null)return;
   var data=RequireGetter(element.GetType(),"Data").Invoke(element,null);
   if(data==null)return;
   var scene=c.StateChoreographerGetter.ReturnType;
   var instanceProp=AccessTools.Property(scene,"Instance");
   var choreographer=instanceProp==null?null:instanceProp.GetValue(null,null);
   if(choreographer==null)return;
   var view=RequireField(scene,"View").GetValue(choreographer);
   ShowEnhancementSlotReset(view,choreographer,data);
  }

  static MatchedSlot FindSlotByDto(object campaign,object hero,int cardId,object slotDto,string enhancementId){
   var controller=RequireGetter(campaign.GetType(),"EnhancementController").Invoke(campaign,null);
   if(controller==null||!(bool)RequireGetter(controller.GetType(),"Enabled").Invoke(controller,null))return null;
   var getter=AccessTools.Method(controller.GetType(),"GetCardModifications",new[]{hero.GetType()});
   var cards=(IList)getter.Invoke(controller,new[]{hero});
   if(cards==null)return null;
   bool shared=!ReferenceEquals(cards,RequireField(hero.GetType(),"CardModifications").GetValue(hero));
   var heroClass=RequireGetter(hero.GetType(),"ClassID").Invoke(hero,null);
   var dtoEffect=RequireField(slotDto.GetType(),"Effect").GetValue(slotDto);
   uint dtoSlotIndex=Convert.ToUInt32(RequireField(slotDto.GetType(),"SlotIndex").GetValue(slotDto));
   var dtoAbilityName=(string)RequireField(slotDto.GetType(),"AbilityName").GetValue(slotDto);
   foreach(var card in cards){
    if(card==null)continue;
    var cid=RequireGetter(card.GetType(),"CardID").Invoke(card,null);
    if(Convert.ToInt32(RequireField(cid.GetType(),"ID").GetValue(cid))!=cardId)continue;
    var def=RequireGetter(card.GetType(),"CardDef").Invoke(card,null);
    if(def==null||!Equals(heroClass,RequireField(def.GetType(),"ClassID").GetValue(def)))continue;
    var slots=(IList)RequireField(card.GetType(),"EnhancedSlots").GetValue(card);
    if(slots==null)continue;
    for(int i=0;i<slots.Count;i++){
     var s=slots[i];
     if(s==null)continue;
     var enhIdObj=RequireGetter(s.GetType(),"EnhancementID").Invoke(s,null);
     var enhId=(string)RequireField(enhIdObj.GetType(),"ID").GetValue(enhIdObj);
     if(!String.Equals(enhId,enhancementId,StringComparison.Ordinal))continue;
     var slotDef=RequireGetter(s.GetType(),"SlotDef").Invoke(s,null);
     if(slotDef==null)continue;
     if(!Equals(RequireField(slotDef.GetType(),"Effect").GetValue(slotDef),dtoEffect))continue;
     if(Convert.ToUInt32(RequireField(slotDef.GetType(),"SlotIndex").GetValue(slotDef))!=dtoSlotIndex)continue;
     if(!String.Equals((string)RequireField(slotDef.GetType(),"AbilityName").GetValue(slotDef),dtoAbilityName,StringComparison.Ordinal))continue;
     return new MatchedSlot{
      Slots=slots,
      ListIndex=i,
      AbilityIndex=Convert.ToInt32(RequireGetter(s.GetType(),"AbilityIndex").Invoke(s,null)),
      SlotIndex=Convert.ToInt32(RequireGetter(s.GetType(),"SlotIndex").Invoke(s,null)),
      CardName=(string)RequireField(def.GetType(),"Name").GetValue(def),
      Shared=shared
     };
    }
   }
   return null;
  }

  static MatchedSlot FindSlotByIndices(object campaign,object hero,int cardId,int abilityIndex,int slotIndex,string enhancementId){
   var controller=RequireGetter(campaign.GetType(),"EnhancementController").Invoke(campaign,null);
   if(controller==null||!(bool)RequireGetter(controller.GetType(),"Enabled").Invoke(controller,null))return null;
   var getter=AccessTools.Method(controller.GetType(),"GetCardModifications",new[]{hero.GetType()});
   var cards=(IList)getter.Invoke(controller,new[]{hero});
   if(cards==null)return null;
   var heroClass=RequireGetter(hero.GetType(),"ClassID").Invoke(hero,null);
   foreach(var card in cards){
    if(card==null)continue;
    var cid=RequireGetter(card.GetType(),"CardID").Invoke(card,null);
    if(Convert.ToInt32(RequireField(cid.GetType(),"ID").GetValue(cid))!=cardId)continue;
    var def=RequireGetter(card.GetType(),"CardDef").Invoke(card,null);
    if(def==null||!Equals(heroClass,RequireField(def.GetType(),"ClassID").GetValue(def)))continue;
    var slots=(IList)RequireField(card.GetType(),"EnhancedSlots").GetValue(card);
    if(slots==null)continue;
    for(int i=0;i<slots.Count;i++){
     var s=slots[i];
     if(s==null)continue;
     if(Convert.ToInt32(RequireGetter(s.GetType(),"AbilityIndex").Invoke(s,null))!=abilityIndex)continue;
     if(Convert.ToInt32(RequireGetter(s.GetType(),"SlotIndex").Invoke(s,null))!=slotIndex)continue;
     var enhIdObj=RequireGetter(s.GetType(),"EnhancementID").Invoke(s,null);
     var enhId=(string)RequireField(enhIdObj.GetType(),"ID").GetValue(enhIdObj);
     if(!String.Equals(enhId,enhancementId,StringComparison.Ordinal))continue;
     return new MatchedSlot{Slots=slots,ListIndex=i,AbilityIndex=abilityIndex,SlotIndex=slotIndex};
    }
   }
   return null;
  }

  internal static void ShowEnhancementSlotReset(object view,object choreographer,object elementParams){
   var c=active;
   if(c==null||!c.IsEnabled()||view==null||choreographer==null||elementParams==null)return;
   var dataType=elementParams.GetType();
   var cardDto=RequireField(dataType,"card").GetValue(elementParams);
   var slotDto=RequireField(dataType,"slot").GetValue(elementParams);
   var enhDto=RequireField(dataType,"enhancement").GetValue(elementParams);
   if(cardDto==null||slotDto==null||enhDto==null)return;
   if(!(bool)RequireField(slotDto.GetType(),"InUse").GetValue(slotDto))return;
   if(!(bool)RequireField(enhDto.GetType(),"Sloted").GetValue(enhDto))return;

   var currentState=RequireGetter(view.GetType(),"CurrentState").Invoke(view,null);
   if(currentState==null||currentState.GetType().FullName!="FHGUI.States.EnhancerViewState")return;
   if(c.ViewCurrentModalGetter!=null&&c.ViewCurrentModalGetter.Invoke(view,null)!=null)return;
   var campaign=c.ViewGameControllerGetter.Invoke(view,null);
   if(campaign==null||!IsInOutpost(c,c.CampaignStateGetter.Invoke(campaign,null)))return;
   var hero=c.ViewSelectedCharGetter.Invoke(view,null);
   if(hero==null||Convert.ToInt32(c.CharPartyState.GetValue(hero))!=c.PartyInParty||!CanControlInView(c,view,hero))return;

   int cardId=Convert.ToInt32(RequireField(cardDto.GetType(),"Id").GetValue(cardDto));
   var enhancementId=(string)RequireField(enhDto.GetType(),"ID").GetValue(enhDto);
   if(String.IsNullOrEmpty(enhancementId))return;
   var match=FindSlotByDto(campaign,hero,cardId,slotDto,enhancementId);
   if(match==null)return;

   var nameKey=(string)RequireField(cardDto.GetType(),"NameLocKey").GetValue(cardDto);
   var cardName=String.IsNullOrEmpty(nameKey)?null:c.TranslateKey(nameKey);
   if(String.IsNullOrEmpty(cardName)||cardName==nameKey)cardName=match.CardName;
   if(String.IsNullOrEmpty(cardName))cardName="#"+cardId;

   var enhName=(string)RequireField(enhDto.GetType(),"NameLocalized").GetValue(enhDto);
   if(String.IsNullOrEmpty(enhName))enhName=enhancementId;

   var heroId=c.CharIdGetter.Invoke(hero,null);
   var modalType=view.GetType().Assembly.GetType("FHGUI.States.GenericModalViewState",false);
   if(modalType==null)return;
   var modalCtor=modalType.GetConstructor(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,null,
    new[]{typeof(string),typeof(string),typeof(string),typeof(string),typeof(Action<bool>),typeof(bool),typeof(bool)},null);
   if(modalCtor==null)return;

   Action<bool> callback=confirmed=>{
    if(!confirmed||!c.IsEnabled())return;
    var current=c.ViewSelectedCharGetter.Invoke(view,null);
    if(current==null||!Equals(heroId,c.CharIdGetter.Invoke(current,null))||!CanControlInView(c,view,current))return;
    c.ChoreographerExecuteCommand.Invoke(choreographer,new object[]{
     ResetEnhancementSlotCommand,
     new object[]{heroId,cardId,match.AbilityIndex,match.SlotIndex,enhancementId}
    });
   };

   string body=String.Format(ResetText(c,1),cardName,enhName)+ResetText(c,match.Shared?2:3);
   var modal=modalCtor.Invoke(new object[]{
    body,
    ResetText(c,0),
    ResetText(c,4),
    Text(c,TextCancel),
    callback,
    true,
    false
   });
   c.ViewPushState.Invoke(view,new object[]{modal,true});
  }

  static object ExecuteEnhancementSlotReset(Contract c,object mp,object command){
   var player=InvokeUnwrapped(c.CommandPlayerIdGetter,command);
   InvokeUnwrapped(c.IsValidPlayer,mp,player);
   var campaign=InvokeUnwrapped(c.MpCampaignControllerGetter,mp);
   var state=InvokeUnwrapped(c.CampaignStateGetter,campaign);
   if(!IsInOutpost(c,state))throw c.CreateMultiplayerException("Card enhancement reset requires outpost downtime");
   var repo=InvokeUnwrapped(c.MpDefRepoGetter,mp);
   var id=InvokeUnwrapped(c.CommandGetData,command,repo,c.CharacterIdType,0);
   var hero=FindCharacter(c,state,id);
   if(hero==null||Convert.ToInt32(c.CharPartyState.GetValue(hero))!=c.PartyInParty)
    throw c.CreateMultiplayerException("Select a party character");
   VerifyPlayerAuthority(c,mp,player,hero,id);

   int cardId=Convert.ToInt32(InvokeUnwrapped(c.CommandGetData,command,repo,typeof(int),1));
   int abilityIndex=Convert.ToInt32(InvokeUnwrapped(c.CommandGetData,command,repo,typeof(int),2));
   int slotIndex=Convert.ToInt32(InvokeUnwrapped(c.CommandGetData,command,repo,typeof(int),3));
   var enhancementId=(string)InvokeUnwrapped(c.CommandGetData,command,repo,typeof(string),4);
   if(String.IsNullOrEmpty(enhancementId))
    throw c.CreateMultiplayerException("Invalid enhancement identifier");

   var match=FindSlotByIndices(campaign,hero,cardId,abilityIndex,slotIndex,enhancementId);
   if(match==null)
    throw c.CreateMultiplayerException("Card enhancement slot unavailable or changed");

   object result;
   InvokeUnwrapped(c.CampaignBeginResult,campaign);
   try { match.Slots.RemoveAt(match.ListIndex); }
   finally { result=InvokeUnwrapped(c.CampaignEndResult,campaign); }
   var response=c.MpResultCtor.Invoke(new[]{result,player});
   InvokeUnwrapped(c.PostProcessCampaignCommand,mp,result,command);
   return response;
  }
 }
}
