using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace FrosthavenLan {
 public static partial class LanItemTransfer {
  static BorrowContract borrowActive;
  static readonly ConditionalWeakTable<object,object> BoundAlchemistElements=new ConditionalWeakTable<object,object>();
  static readonly ConditionalWeakTable<object,Delegate> BoundShopRightClicks=new ConditionalWeakTable<object,Delegate>();

  static readonly Dictionary<string,string[]> BorrowCopy=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase){
   {"en",new[]{"Borrow","All copies in active party ({0})","Borrow Item","Borrow \"{0}\" for {1} from a roster character:","Borrow","Equipped","Borrowed \"{0}\" from {1}","\"{0}\" is out of stock — all copies are held by active party members ({1})","{1} already owns \"{0}\""}},
   {"de",new[]{"Ausleihen","Alle Exemplare in der aktiven Gruppe ({0})","Gegenstand ausleihen","„{0}“ für {1} von einem Reserve-Charakter ausleihen:","Ausleihen","Ausgerüstet","„{0}“ von {1} ausgeliehen","„{0}“ ist vergriffen – alle Exemplare sind in der aktiven Gruppe ({1})","{1} besitzt „{0}“ bereits"}},
   {"fr",new[]{"Emprunter","Tous les exemplaires sont dans le groupe actif ({0})","Emprunter l’objet","Emprunter « {0} » pour {1} auprès d’un personnage en réserve :","Emprunter","Équipé","« {0} » emprunté à {1}","« {0} » est épuisé — tous les exemplaires sont dans le groupe actif ({1})","{1} possède déjà « {0} »"}},
   {"it",new[]{"Prendi","Tutte le copie sono nel gruppo attivo ({0})","Prendi in prestito","Prendi in prestito \"{0}\" per {1} da un personaggio in riserva:","Prendi","Equipaggiato","Preso in prestito \"{0}\" da {1}","\"{0}\" esaurito — tutte le copie sono nel gruppo attivo ({1})","{1} possiede già \"{0}\""}},
   {"es",new[]{"Pedir prestado","Todas las copias están en el grupo activo ({0})","Pedir objeto prestado","Pedir prestado \"{0}\" para {1} de un personaje en reserva:","Pedir prestado","Equipado","Se tomó \"{0}\" de {1}","\"{0}\" está agotado — todas las copias están en el grupo activo ({1})","{1} ya posee \"{0}\""}},
   {"pt",new[]{"Pegar","Todas as cópias estão no grupo ativo ({0})","Pegar item emprestado","Pegar \"{0}\" emprestado para {1} de um personagem na reserva:","Pegar","Equipado","\"{0}\" obtido de {1}","\"{0}\" esgotado — todas as cópias estão no grupo ativo ({1})","{1} já possui \"{0}\""}},
   {"hu",new[]{"Kölcsönzés","Minden példány az aktív csapatban van ({0})","Tárgy kölcsönzése","„{0}” kölcsönzése {1} számára egy tartalék karaktertől:","Kölcsönzés","Felszerelve","„{0}” átvéve {1} karaktertől","„{0}” elfogyott — minden példány az aktív csapatban van ({1})","{1} már birtokolja: „{0}”"}},
   {"ru",new[]{"Взять","Все копии в активном отряде ({0})","Взять предмет","Взять «{0}» для {1} у персонажа из резерва:","Взять","Надето","Предмет «{0}» взят у {1}","«{0}» закончился — все копии у активного отряда ({1})","У {1} уже есть «{0}»"}},
   {"zh-CN",new[]{"借用","队伍中已用完（持有者：{0}）","借取装备","从待命角色借取「{0}」给 {1}：","借取","已装备","已从 {1} 借取「{0}」","「{0}」在队伍中已用完（持有者：{1}）","{1} 已拥有「{0}」"}},
   {"zh-TW",new[]{"借用","隊伍中已用完（持有者：{0}）","借取裝備","從待命角色借取「{0}」給 {1}：","借取","已裝備","已從 {1} 借取「{0}」","「{0}」在隊伍中已用完（持有者：{1}）","{1} 已擁有「{0}」"}},
   {"ja",new[]{"借りる","パーティ内で在庫切れ（所持：{0}）","アイテムを借りる","控えキャラクターから「{0}」を {1} に借ります：","借りる","装備中","{1} から「{0}」を借りました","「{0}」は在庫切れです（パーティ内所持：{1}）","{1} はすでに「{0}」を所持しています"}},
   {"ko",new[]{"빌리기","파티에서 모두 사용 중 (보유: {0})","아이템 빌리기","대기 캐릭터에게서 \"{0}\"을(를) {1}에게 빌립니다:","빌리기","장착됨","{1}에게서 \"{0}\"을(를) 빌렸습니다","\"{0}\"의 재고가 없습니다 — 모두 현재 파티가 보유 중입니다 ({1})","{1}은(는) 이미 \"{0}\"을(를) 보유 중입니다"}},
  };

  const int BorrowTextHint=0;
  const int BorrowTextUsedUpHint=1;
  const int BorrowTextTitle=2;
  const int BorrowTextBody=3;
  const int BorrowTextConfirm=4;
  const int BorrowTextEquipped=5;
  const int BorrowTextSuccessToast=6;
  const int BorrowTextUsedUpToast=7;
  const int BorrowTextAlreadyOwnedToast=8;

  sealed class BorrowContract {
   internal readonly Type ItemDefType;
   internal readonly FieldInfo ItemDefQuantity;
   internal readonly MethodInfo ItemDefCanBePurchased, ItemDefCanBeCrafted, ItemDefCanBeBrewed;

   internal readonly FieldInfo ItemDtoQuantity, ItemDtoMaxQuantity, ItemDtoCanBuy, ItemDtoOwnedInstance;
   internal readonly FieldInfo ItemDtoShowCost, ItemDtoCraftCost, ItemDtoResourceCost;
   internal readonly MethodInfo ItemDtoFromItemDefStacked;
   internal readonly ConstructorInfo ItemDtoFromDefCtor, ResourceCostDtoCtor;

   internal readonly FieldInfo ViewModules, ModulesToastNotifications;
   internal readonly MethodInfo ToastShowNotification;

   internal readonly FieldInfo ServiceView;
   internal readonly MethodInfo ItemServiceGetPurchasable, ItemServiceIsTravellingMerchant, ItemServiceOverrideGoldCost;
   internal readonly MethodInfo CraftServiceGetCraftable, CraftServiceFillCraftCost;

   internal readonly FieldInfo ShopViewShopInteractions, CraftViewShopInteractions;
   internal readonly MethodInfo ShopViewShopTooltip, CraftViewShopTooltip;

   internal readonly MethodInfo AlchemistViewOnShow, AlchemistViewRecipeHints;
   internal readonly FieldInfo AlchemistViewInteractions;
   internal readonly FieldInfo AlchemistOnRightClick;
   internal readonly MethodInfo AlchemistElementInit, AlchemistElementDataGetter;
   internal readonly FieldInfo AlchemistElementButton;
   internal readonly FieldInfo AlchemistParamsRecipeDto, AlchemistParamsInteractions;
   internal readonly FieldInfo BrewableDtoId, BrewableDtoPotion, BrewableDtoRemainingCrafts, BrewableDtoHidden;

   internal BorrowContract(Assembly game,Contract c){
    ItemDefType=c.ItemDefId.DeclaringType;
    ItemDefQuantity=AccessTools.Field(ItemDefType,"Quantity");
    var canBuyProp=AccessTools.Property(ItemDefType,"CanBePurchased");
    ItemDefCanBePurchased=canBuyProp==null?null:canBuyProp.GetGetMethod(true);
    var canCraftProp=AccessTools.Property(ItemDefType,"CanBeCrafted");
    ItemDefCanBeCrafted=canCraftProp==null?null:canCraftProp.GetGetMethod(true);
    var canBrewProp=AccessTools.Property(ItemDefType,"CanBeBrewed");
    ItemDefCanBeBrewed=canBrewProp==null?null:canBrewProp.GetGetMethod(true);

    var itemDtoType=c.ItemDtoId.DeclaringType;
    ItemDtoQuantity=AccessTools.Field(itemDtoType,"Quantity");
    ItemDtoMaxQuantity=AccessTools.Field(itemDtoType,"MaxQuantity");
    ItemDtoCanBuy=AccessTools.Field(itemDtoType,"CanBuy");
    ItemDtoOwnedInstance=AccessTools.Field(itemDtoType,"OwnedInstance");
    ItemDtoShowCost=AccessTools.Field(itemDtoType,"ShowCost");
    ItemDtoCraftCost=AccessTools.Field(itemDtoType,"CraftCost");
    ItemDtoResourceCost=AccessTools.Field(itemDtoType,"ResourceCost");
    if(ItemDtoCraftCost!=null&&ItemDtoResourceCost!=null)
     ResourceCostDtoCtor=FindConstructor(ItemDtoResourceCost.FieldType,ItemDtoCraftCost.FieldType);
    var charType=c.ViewSelectedCharGetter.ReturnType;
    var itemEnumType=typeof(IEnumerable<>).MakeGenericType(ItemDefType);
    var overrideCostType=typeof(Func<,>).MakeGenericType(ItemDefType,typeof(uint));
    ItemDtoFromItemDefStacked=AccessTools.Method(itemDtoType,"FromItemDefStacked",new[]{itemEnumType,charType,typeof(bool),typeof(bool),overrideCostType});
    ItemDtoFromDefCtor=FindConstructor(itemDtoType,ItemDefType,typeof(uint?));

    var mapView=c.ViewSelectedCharGetter.DeclaringType;
    ViewModules=AccessTools.Field(mapView,"Modules");
    if(ViewModules!=null){
     ModulesToastNotifications=AccessTools.Field(ViewModules.FieldType,"ToastNotifications");
     if(ModulesToastNotifications!=null)
      ToastShowNotification=AccessTools.Method(ModulesToastNotifications.FieldType,"ShowNotification",new[]{typeof(string)});
    }

    var mapService=game.GetType("FHGUI.Services.FHMapViewService",false);
    if(mapService!=null)ServiceView=AccessTools.Field(mapService,"_view");

    var itemService=game.GetType("FHGUI.Services.ItemViewService",false);
    if(itemService!=null){
     if(ServiceView==null)ServiceView=AccessTools.Field(itemService,"_view");
     ItemServiceGetPurchasable=AccessTools.Method(itemService,"GetPurchasableItems",new[]{charType,typeof(bool)});
     var travellingProp=AccessTools.Property(itemService,"IsTravellingMerchant");
     ItemServiceIsTravellingMerchant=travellingProp==null?null:travellingProp.GetGetMethod(true);
     ItemServiceOverrideGoldCost=AccessTools.Method(itemService,"OverrideGoldCost",new[]{ItemDefType,charType});
    }

    var craftService=game.GetType("FHGUI.Services.CraftingViewService",false);
    if(craftService!=null){
     CraftServiceGetCraftable=AccessTools.Method(craftService,"GetCraftableItems",new[]{charType,typeof(bool)});
     CraftServiceFillCraftCost=AccessTools.Method(craftService,"FillItemCraftCost",new[]{ItemDefType,charType});
    }

    var shopView=game.GetType("FHGUI.States.ShopViewState",false);
    if(shopView!=null){
     ShopViewShopInteractions=AccessTools.Field(shopView,"_shopElementInteractions");
     ShopViewShopTooltip=AccessTools.Method(shopView,"ShopTooltipParams",new[]{itemDtoType});
    }

    var craftView=game.GetType("FHGUI.States.CraftingViewState",false);
    if(craftView!=null){
     CraftViewShopInteractions=AccessTools.Field(craftView,"_shopElementInteractions");
     CraftViewShopTooltip=AccessTools.Method(craftView,"ShopTooltipParams",new[]{itemDtoType});
    }

    var alchemistView=game.GetType("FHGUI.States.AlchemistViewState",false);
    var recipeDtoType=game.GetType("FHGUI.DTO.BrewableRecipeDTO",false);
    if(alchemistView!=null&&recipeDtoType!=null){
     AlchemistViewOnShow=AccessTools.Method(alchemistView,"OnShow",Type.EmptyTypes);
     AlchemistViewRecipeHints=AccessTools.Method(alchemistView,"RecipeTooltipHints",new[]{recipeDtoType});
     AlchemistViewInteractions=AccessTools.Field(alchemistView,"_alchemistInventoryElementInteractions");
     if(AlchemistViewInteractions!=null)
      AlchemistOnRightClick=AccessTools.Field(AlchemistViewInteractions.FieldType,"OnRightClick");
     BrewableDtoId=AccessTools.Field(recipeDtoType,"ID");
     BrewableDtoPotion=AccessTools.Field(recipeDtoType,"Potion");
     BrewableDtoRemainingCrafts=AccessTools.Field(recipeDtoType,"RemainingCrafts");
     BrewableDtoHidden=AccessTools.Field(recipeDtoType,"Hidden");
    }

    var alchemistElement=game.GetType("FHGUI.Modules.UIAlchemistInventoryElement",false);
    if(alchemistElement!=null){
     var paramsType=alchemistElement.GetNestedType("Params",BindingFlags.Public|BindingFlags.NonPublic);
     if(paramsType!=null){
      AlchemistElementInit=AccessTools.Method(alchemistElement,"Init",new[]{paramsType});
      var dataProp=AccessTools.Property(alchemistElement,"Data");
      AlchemistElementDataGetter=dataProp==null?null:dataProp.GetGetMethod(true);
      AlchemistElementButton=AccessTools.Field(alchemistElement,"m_Button");
      AlchemistParamsRecipeDto=AccessTools.Field(paramsType,"RecipeDto");
      AlchemistParamsInteractions=AccessTools.Field(paramsType,"ElementInteractions");
     }
    }
   }
  }

  static string BorrowText(Contract c,int index){
   string[] table;
   var lang=ResolveLanguage(c.CurrentLanguage());
   if(!BorrowCopy.TryGetValue(lang,out table))table=BorrowCopy["en"];
   return table[index];
  }

  static void InstallItemBorrow(Harmony harmony,Assembly game,Contract c,Action<string> diagnostic){
   borrowActive=null;
   try {
    var b=new BorrowContract(game,c);
    borrowActive=b;
    if(b.ItemServiceGetPurchasable!=null&&b.ServiceView!=null&&b.ItemDtoQuantity!=null&&b.ItemDtoMaxQuantity!=null)
     harmony.Patch(b.ItemServiceGetPurchasable,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterGetPurchasableItems"));
    if(b.CraftServiceGetCraftable!=null&&b.ServiceView!=null&&b.ItemDtoQuantity!=null&&b.ItemDtoMaxQuantity!=null)
     harmony.Patch(b.CraftServiceGetCraftable,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterGetCraftableItems"));
    if(b.ShopViewShopTooltip!=null)
     harmony.Patch(b.ShopViewShopTooltip,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterShopItemTooltipParams"));
    if(b.CraftViewShopTooltip!=null)
     harmony.Patch(b.CraftViewShopTooltip,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterShopItemTooltipParams"));
    if(b.AlchemistViewOnShow!=null&&b.AlchemistViewInteractions!=null&&b.AlchemistOnRightClick!=null)
     harmony.Patch(b.AlchemistViewOnShow,prefix:new HarmonyMethod(typeof(LanItemTransfer),"BeforeAlchemistViewShow"));
    if(b.AlchemistViewRecipeHints!=null)
     harmony.Patch(b.AlchemistViewRecipeHints,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterAlchemistRecipeTooltipHints"));
    if(b.AlchemistElementInit!=null&&b.AlchemistElementButton!=null&&b.AlchemistElementDataGetter!=null
     &&b.AlchemistParamsInteractions!=null&&b.AlchemistOnRightClick!=null)
     harmony.Patch(b.AlchemistElementInit,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterAlchemistElementInit"));
   } catch(Exception error){
    borrowActive=null;
    diagnostic("Character item borrow unavailable: "+error);
   }
  }

  static void BindShopBorrowRightClick(Contract c,object viewState,FieldInfo shopInteractionsField){
   var b=borrowActive;
   if(b==null||shopInteractionsField==null)return;
   var interactions=shopInteractionsField.GetValue(viewState);
   if(interactions==null)return;
   Delegate handler;
   if(!BoundShopRightClicks.TryGetValue(viewState,out handler)){
    handler=CreateSingleArgDelegate(
     c.InvOnRightClick.FieldType,
     element=>HandleShopElementRightClick(viewState,element)
    );
    BoundShopRightClicks.Add(viewState,handler);
   }
   EnsureDelegateAttached(c.InvOnRightClick,interactions,handler);
  }

  public static void BeforeAlchemistViewShow(object __instance){
   var c=active;
   var b=borrowActive;
   if(c==null||b==null||__instance==null||b.AlchemistViewInteractions==null||b.AlchemistOnRightClick==null)return;
   try {
    if(!c.IsEnabled())return;
    var interactions=b.AlchemistViewInteractions.GetValue(__instance);
    if(interactions==null)return;
    Delegate handler;
    if(!BoundShopRightClicks.TryGetValue(__instance,out handler)){
     handler=CreateSingleArgDelegate(
      b.AlchemistOnRightClick.FieldType,
      slotParams=>HandleAlchemistRightClick(__instance,slotParams)
     );
     BoundShopRightClicks.Add(__instance,handler);
    }
    EnsureDelegateAttached(b.AlchemistOnRightClick,interactions,handler);
   } catch(Exception error){
    borrowActive=null;
    c.Diagnostic("Character item borrow alchemist UI disabled: "+error);
   }
  }

  public static void AfterAlchemistElementInit(object __instance){
   var c=active;
   var b=borrowActive;
   if(c==null||b==null||__instance==null)return;
   try {
    if(!c.IsEnabled())return;
    object existing;
    if(BoundAlchemistElements.TryGetValue(__instance,out existing))return;
    var button=b.AlchemistElementButton.GetValue(__instance);
    if(button==null)return;
    var onRightClickProp=AccessTools.Property(button.GetType(),"onRightClick");
    var rightClickEvent=onRightClickProp==null?null:onRightClickProp.GetValue(button,null);
    if(rightClickEvent==null)return;
    var add=rightClickEvent.GetType().GetMethod("AddListener");
    if(add==null)return;
    var element=__instance;
    var listener=CreateNoArgDelegate(add.GetParameters()[0].ParameterType,()=>{
     try {
      var curC=active;
      var curB=borrowActive;
      if(curC==null||curB==null||!curC.IsEnabled())return;
      var data=curB.AlchemistElementDataGetter.Invoke(element,null);
      if(data==null)return;
      var interactions=curB.AlchemistParamsInteractions.GetValue(data);
      if(interactions==null)return;
      var cb=curB.AlchemistOnRightClick.GetValue(interactions) as Delegate;
      if(cb!=null)cb.DynamicInvoke(data);
     } catch(Exception error){
      if(active!=null)active.Diagnostic("Alchemist right-click borrow failed: "+error);
     }
    });
    add.Invoke(rightClickEvent,new object[]{listener});
    BoundAlchemistElements.Add(__instance,listener);
   } catch(Exception error){
    c.Diagnostic("Alchemist element right-click binding failed: "+error);
   }
  }

  static bool IsItemDefFlagTrue(MethodInfo getter,object itemDef){
   if(getter==null||itemDef==null)return false;
   return (bool)getter.Invoke(itemDef,null);
  }

  static void FindItemHolders(Contract c,object campaignState,object itemId,object excludeCharId,out List<object> idleHolders,out List<object> partyHolders){
   idleHolders=new List<object>();
   partyHolders=new List<object>();
   var activeChars=c.CampaignActiveCharactersGetter.Invoke(campaignState,null) as IEnumerable;
   if(activeChars==null)return;
   foreach(var ch in activeChars){
    if(ch==null||!IsCreatedCharacter(c,ch))continue;
    if(excludeCharId!=null&&Equals(c.CharIdGetter.Invoke(ch,null),excludeCharId))continue;
    if(!CharacterOwnsItem(c,ch,itemId))continue;
    int state=Convert.ToInt32(c.CharPartyState.GetValue(ch));
    if(state==c.PartyRemoved)idleHolders.Add(ch);
    else if(state==c.PartyInParty)partyHolders.Add(ch);
   }
  }

  static List<object> CollectOutOfStockOwnedItemDefs(Contract c,object campaignState,IDictionary itemsDict,HashSet<object> existingIds,Func<object,bool> predicate){
   var result=new List<object>();
   var added=new HashSet<object>();
   var activeChars=c.CampaignActiveCharactersGetter.Invoke(campaignState,null) as IEnumerable;
   if(activeChars==null||itemsDict==null)return result;
   foreach(var ch in activeChars){
    if(ch==null||!IsCreatedCharacter(c,ch))continue;
    CollectCharacterMissingItemDefs(c,c.CharTuckedItemIds.GetValue(ch) as IList,itemsDict,existingIds,added,predicate,result);
    CollectCharacterMissingItemDefs(c,c.CharEquippedItemIds.GetValue(ch) as IList,itemsDict,existingIds,added,predicate,result);
   }
   return result;
  }

  static void CollectCharacterMissingItemDefs(Contract c,IList itemIds,IDictionary itemsDict,HashSet<object> existingIds,HashSet<object> added,Func<object,bool> predicate,List<object> result){
   if(itemIds==null)return;
   foreach(var itemId in itemIds){
    if(itemId==null||existingIds.Contains(itemId)||added.Contains(itemId))continue;
    if(!itemsDict.Contains(itemId))continue;
    var itemDef=itemsDict[itemId];
    if(itemDef==null||!predicate(itemDef))continue;
    added.Add(itemId);
    result.Add(itemDef);
   }
  }

  static ConstructorInfo FindConstructor(Type type,params Type[] paramTypes){
   if(type==null)return null;
   foreach(var ctor in type.GetConstructors(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)){
    try {
     var ps=ctor.GetParameters();
     if(ps.Length!=paramTypes.Length)continue;
     bool match=true;
     for(int i=0;i<ps.Length;i++){
      if(ps[i].ParameterType!=paramTypes[i]){match=false;break;}
     }
     if(match)return ctor;
    } catch {
     // Skip overloads whose parameter types fail to load on this runtime.
    }
   }
   return null;
  }

  static void MarkOutOfStockDto(Contract c,BorrowContract b,object dto,object itemDef,object selectedChar,object itemId){
   if(dto==null)return;
   if(b.ItemDtoQuantity!=null)b.ItemDtoQuantity.SetValue(dto,(uint)0);
   if(b.ItemDtoMaxQuantity!=null&&b.ItemDefQuantity!=null){
    uint rawQty=(uint)b.ItemDefQuantity.GetValue(itemDef);
    int maxQty=rawQty>(uint)Int32.MaxValue?-1:(int)rawQty;
    b.ItemDtoMaxQuantity.SetValue(dto,maxQty);
   }
   if(b.ItemDtoCanBuy!=null)b.ItemDtoCanBuy.SetValue(dto,false);
   if(b.ItemDtoOwnedInstance!=null&&selectedChar!=null&&itemId!=null)
    b.ItemDtoOwnedInstance.SetValue(dto,CharacterOwnsItem(c,selectedChar,itemId));
  }

  static object BuildShopOutOfStockDto(Contract c,BorrowContract b,object itemService,object itemDef,object character){
   if(b.ItemDtoFromItemDefStacked!=null){
    var listType=typeof(List<>).MakeGenericType(b.ItemDefType);
    var single=(IList)Activator.CreateInstance(listType);
    single.Add(itemDef);
    Delegate overrideCost=null;
    if(b.ItemServiceOverrideGoldCost!=null){
     var param=Expression.Parameter(b.ItemDefType,"def");
     var call=Expression.Call(
      Expression.Constant(itemService),
      b.ItemServiceOverrideGoldCost,
      param,
      Expression.Constant(character,c.ViewSelectedCharGetter.ReturnType)
     );
     var funcType=typeof(Func<,>).MakeGenericType(b.ItemDefType,typeof(uint));
     overrideCost=Expression.Lambda(funcType,call,param).Compile();
    }
    var dtos=b.ItemDtoFromItemDefStacked.Invoke(null,new object[]{single,character,true,false,overrideCost}) as IList;
    if(dtos!=null&&dtos.Count>0)return dtos[0];
   }
   if(b.ItemDtoFromDefCtor!=null)
    return b.ItemDtoFromDefCtor.Invoke(new object[]{itemDef,null});
   return null;
  }

  public static void AfterGetPurchasableItems(object __instance,object __0,bool __1,object __result){
   var c=active;
   var b=borrowActive;
   if(c==null||b==null||__instance==null||__0==null||__result==null)return;
   try {
    if(!c.IsEnabled())return;
    if(!IsCreatedCharacter(c,__0))return;
    var list=__result as IList;
    if(list==null)return;
    if(b.ItemServiceIsTravellingMerchant!=null&&(bool)b.ItemServiceIsTravellingMerchant.Invoke(__instance,null))return;
    var view=b.ServiceView.GetValue(__instance);
    if(view==null)return;
    var campaignController=c.ViewGameControllerGetter.Invoke(view,null);
    if(campaignController==null)return;
    var campaignState=c.CampaignStateGetter.Invoke(campaignController,null);
    if(!IsInOutpost(c,campaignState))return;

    var existingIds=new HashSet<object>();
    foreach(var dto in list){
     if(dto!=null)existingIds.Add(c.ItemDtoId.GetValue(dto));
    }
    var defRepo=c.CampaignDefRepoGetter.Invoke(campaignController,null);
    var itemsDict=c.DefRepoItems.GetValue(defRepo) as IDictionary;
    var missing=CollectOutOfStockOwnedItemDefs(c,campaignState,itemsDict,existingIds,def=>
     IsItemDefFlagTrue(b.ItemDefCanBePurchased,def)&&!IsItemDefFlagTrue(b.ItemDefCanBeBrewed,def)&&!IsItemDefFlagTrue(b.ItemDefCanBeCrafted,def)
    );
    foreach(var itemDef in missing){
     var dto=BuildShopOutOfStockDto(c,b,__instance,itemDef,__0);
     if(dto==null)continue;
     MarkOutOfStockDto(c,b,dto,itemDef,__0,c.ItemDefId.GetValue(itemDef));
     list.Add(dto);
    }
   } catch(Exception error){
    c.Diagnostic("Character item borrow shop list failed: "+error);
   }
  }

  public static void AfterGetCraftableItems(object __instance,object __0,bool __1,object __result){
   var c=active;
   var b=borrowActive;
   if(c==null||b==null||__instance==null||__0==null||__result==null)return;
   try {
    if(!c.IsEnabled())return;
    if(!IsCreatedCharacter(c,__0))return;
    var list=__result as IList;
    if(list==null)return;
    var view=b.ServiceView.GetValue(__instance);
    if(view==null)return;
    var campaignController=c.ViewGameControllerGetter.Invoke(view,null);
    if(campaignController==null)return;
    var campaignState=c.CampaignStateGetter.Invoke(campaignController,null);
    if(!IsInOutpost(c,campaignState))return;

    var existingIds=new HashSet<object>();
    foreach(var dto in list){
     if(dto!=null)existingIds.Add(c.ItemDtoId.GetValue(dto));
    }
    var defRepo=c.CampaignDefRepoGetter.Invoke(campaignController,null);
    var itemsDict=c.DefRepoItems.GetValue(defRepo) as IDictionary;
    var missing=CollectOutOfStockOwnedItemDefs(c,campaignState,itemsDict,existingIds,def=>
     IsItemDefFlagTrue(b.ItemDefCanBeCrafted,def)
    );
    foreach(var itemDef in missing){
     object dto=b.CraftServiceFillCraftCost!=null
      ?b.CraftServiceFillCraftCost.Invoke(__instance,new object[]{itemDef,__0})
      :(b.ItemDtoFromDefCtor!=null?b.ItemDtoFromDefCtor.Invoke(new object[]{itemDef,null}):null);
     if(dto==null)continue;
     if(b.ItemDtoShowCost!=null)b.ItemDtoShowCost.SetValue(dto,true);
     if(b.ItemDtoCraftCost!=null&&b.ItemDtoResourceCost!=null&&b.ResourceCostDtoCtor!=null){
      var craftCost=b.ItemDtoCraftCost.GetValue(dto);
      if(craftCost!=null)b.ItemDtoResourceCost.SetValue(dto,b.ResourceCostDtoCtor.Invoke(new object[]{craftCost}));
     }
     MarkOutOfStockDto(c,b,dto,itemDef,__0,c.ItemDefId.GetValue(itemDef));
     list.Add(dto);
    }
   } catch(Exception error){
    c.Diagnostic("Character item borrow craft list failed: "+error);
   }
  }

  static bool TryResolveBorrowContext(Contract c,object viewState,out object view,out object campaignController,out object campaignState,out object selectedChar){
   view=campaignController=campaignState=selectedChar=null;
   if(c==null||viewState==null||!c.IsEnabled())return false;
   view=c.StateViewGetter.Invoke(viewState,null);
   if(view==null)return false;
   campaignController=c.ViewGameControllerGetter.Invoke(view,null);
   if(campaignController==null)return false;
   campaignState=c.CampaignStateGetter.Invoke(campaignController,null);
   if(!IsInOutpost(c,campaignState))return false;
   selectedChar=c.ViewSelectedCharGetter.Invoke(view,null);
   if(!IsCreatedCharacter(c,selectedChar))return false;
   if(!CanControlInView(c,view,selectedChar))return false;
   return true;
  }

  static string FormatHolderNames(Contract c,List<object> holders){
   var names=new List<string>(holders.Count);
   foreach(var ch in holders){
    var name=(string)c.CharName.GetValue(ch);
    if(!String.IsNullOrWhiteSpace(name))names.Add(name);
   }
   return String.Join(", ",names.ToArray());
  }

  static object BuildBorrowTooltipHint(Contract c,object viewState,object itemId,bool isOutOfStock){
   object view, campaignController, campaignState, selectedChar;
   if(!TryResolveBorrowContext(c,viewState,out view,out campaignController,out campaignState,out selectedChar))return null;
   if(itemId==null||CharacterOwnsItem(c,selectedChar,itemId))return null;

   var defRepo=c.CampaignDefRepoGetter.Invoke(campaignController,null);
   var itemsDict=c.DefRepoItems.GetValue(defRepo) as IDictionary;
   if(itemsDict==null||!itemsDict.Contains(itemId))return null;
   var itemDef=itemsDict[itemId];

   var selectedId=c.CharIdGetter.Invoke(selectedChar,null);
   List<object> idleHolders, partyHolders;
   FindItemHolders(c,campaignState,itemId,selectedId,out idleHolders,out partyHolders);

   var charController=c.CampaignCharControllerGetter.Invoke(campaignController,null);
   if(idleHolders.Count>0&&(bool)c.CanHaveItem.Invoke(charController,new object[]{selectedChar,itemDef,false})){
    var hint=Activator.CreateInstance(c.TooltipHintType);
    c.TooltipHintText.SetValue(hint,c.FormatHint(BorrowText(c,BorrowTextHint)));
    c.TooltipHintIsAction.SetValue(hint,true);
    return hint;
   }
   if(isOutOfStock&&partyHolders.Count>0){
    var hint=Activator.CreateInstance(c.TooltipHintType);
    string text=String.Format(BorrowText(c,BorrowTextUsedUpHint),FormatHolderNames(c,partyHolders));
    c.TooltipHintText.SetValue(hint,text);
    c.TooltipHintIsAction.SetValue(hint,false);
    return hint;
   }
   return null;
  }

  static Array AppendTooltipHint(Contract c,Array oldHints,object hint){
   int oldLen=oldHints==null?0:oldHints.Length;
   var newHints=Array.CreateInstance(c.TooltipHintType,oldLen+1);
   if(oldLen>0)Array.Copy(oldHints,newHints,oldLen);
   newHints.SetValue(hint,oldLen);
   return newHints;
  }

  public static void AfterShopItemTooltipParams(object __instance,object __0,object __result){
   var c=active;
   var b=borrowActive;
   if(c==null||b==null||__instance==null||__0==null||__result==null)return;
   try {
    var itemId=c.ItemDtoId.GetValue(__0);
    bool isOutOfStock=b.ItemDtoQuantity!=null&&Convert.ToUInt32(b.ItemDtoQuantity.GetValue(__0))==0;
    var hint=BuildBorrowTooltipHint(c,__instance,itemId,isOutOfStock);
    if(hint==null)return;
    var data=c.TooltipParamsData.GetValue(__result);
    var oldHints=c.TooltipDataHints.GetValue(data) as Array;
    c.TooltipDataHints.SetValue(data,AppendTooltipHint(c,oldHints,hint));
    c.TooltipParamsData.SetValue(__result,data);
   } catch(Exception error){
    c.Diagnostic("Character item borrow tooltip failed: "+error);
   }
  }

  public static void AfterAlchemistRecipeTooltipHints(object __instance,object __0,ref object __result){
   var c=active;
   var b=borrowActive;
   if(c==null||b==null||__instance==null||__0==null)return;
   try {
    if(b.BrewableDtoHidden!=null&&(bool)b.BrewableDtoHidden.GetValue(__0))return;
    var itemId=b.BrewableDtoId.GetValue(__0);
    bool isOutOfStock=b.BrewableDtoRemainingCrafts!=null&&Convert.ToInt32(b.BrewableDtoRemainingCrafts.GetValue(__0))<=0;
    var hint=BuildBorrowTooltipHint(c,__instance,itemId,isOutOfStock);
    if(hint==null)return;
    __result=AppendTooltipHint(c,__result as Array,hint);
   } catch(Exception error){
    c.Diagnostic("Character item borrow alchemist tooltip failed: "+error);
   }
  }

  static void ShowBorrowToast(Contract c,BorrowContract b,object view,string message){
   if(b==null||b.ViewModules==null||b.ModulesToastNotifications==null||b.ToastShowNotification==null||view==null||String.IsNullOrEmpty(message))return;
   try {
    var modules=b.ViewModules.GetValue(view);
    if(modules==null)return;
    var container=b.ModulesToastNotifications.GetValue(modules);
    if(container==null)return;
    b.ToastShowNotification.Invoke(container,new object[]{message});
   } catch(Exception error){
    c.Diagnostic("Character item borrow toast failed: "+error);
   }
  }

  static void HandleShopElementRightClick(object viewState,object element){
   var c=active;
   var b=borrowActive;
   if(c==null||b==null||viewState==null||element==null)return;
   try {
    if(c.ItemElementIsEmptyGetter!=null&&(bool)c.ItemElementIsEmptyGetter.Invoke(element,null))return;
    var itemDto=c.ItemElementItemDataGetter.Invoke(element,null);
    var itemId=c.ItemElementItemIdGetter.Invoke(element,null);
    bool isOutOfStock=itemDto!=null&&b.ItemDtoQuantity!=null&&Convert.ToUInt32(b.ItemDtoQuantity.GetValue(itemDto))==0;
    HandleBorrowRightClick(c,b,viewState,itemId,itemDto,isOutOfStock);
   } catch(Exception error){
    c.Diagnostic("Character item borrow shop click failed: "+error);
   }
  }

  static void HandleAlchemistRightClick(object viewState,object slotParams){
   var c=active;
   var b=borrowActive;
   if(c==null||b==null||viewState==null||slotParams==null||b.AlchemistParamsRecipeDto==null)return;
   try {
    var recipeDto=b.AlchemistParamsRecipeDto.GetValue(slotParams);
    if(recipeDto==null)return;
    if(b.BrewableDtoHidden!=null&&(bool)b.BrewableDtoHidden.GetValue(recipeDto))return;
    var itemId=b.BrewableDtoId.GetValue(recipeDto);
    var itemDto=b.BrewableDtoPotion==null?null:b.BrewableDtoPotion.GetValue(recipeDto);
    bool isOutOfStock=b.BrewableDtoRemainingCrafts!=null&&Convert.ToInt32(b.BrewableDtoRemainingCrafts.GetValue(recipeDto))<=0;
    HandleBorrowRightClick(c,b,viewState,itemId,itemDto,isOutOfStock);
   } catch(Exception error){
    c.Diagnostic("Character item borrow alchemist click failed: "+error);
   }
  }

  static string FormatBorrowHolderLabel(Contract c,object holder,object itemId){
   string label=FormatTargetLabel(c,holder,true);
   var equipped=c.CharEquippedItemIds.GetValue(holder) as IList;
   if(equipped!=null&&equipped.Contains(itemId))
    label+=" ["+BorrowText(c,BorrowTextEquipped)+"]";
   return label;
  }

  static void HandleBorrowRightClick(Contract c,BorrowContract b,object viewState,object itemId,object itemDto,bool isOutOfStock){
   object view, campaignController, campaignState, selectedChar;
   if(!TryResolveBorrowContext(c,viewState,out view,out campaignController,out campaignState,out selectedChar))return;
   if(itemId==null)return;
   if(c.ViewCurrentModalGetter!=null){
    var currentModal=c.ViewCurrentModalGetter.Invoke(view,null);
    if(currentModal!=null&&c.GenericListModalType.IsInstanceOfType(currentModal))return;
   }

   var defRepo=c.CampaignDefRepoGetter.Invoke(campaignController,null);
   var itemsDict=c.DefRepoItems.GetValue(defRepo) as IDictionary;
   if(itemsDict==null||!itemsDict.Contains(itemId))return;
   var itemDef=itemsDict[itemId];
   string itemName=FormatItemName(c,itemDto,itemDef);
   string selectedName=(string)c.CharName.GetValue(selectedChar)??String.Empty;

   if(CharacterOwnsItem(c,selectedChar,itemId)){
    if(isOutOfStock)
     ShowBorrowToast(c,b,view,String.Format(BorrowText(c,BorrowTextAlreadyOwnedToast),itemName,selectedName));
    return;
   }

   var selectedId=c.CharIdGetter.Invoke(selectedChar,null);
   List<object> idleHolders, partyHolders;
   FindItemHolders(c,campaignState,itemId,selectedId,out idleHolders,out partyHolders);

   var charController=c.CampaignCharControllerGetter.Invoke(campaignController,null);
   if(idleHolders.Count==0){
    if(isOutOfStock&&partyHolders.Count>0)
     ShowBorrowToast(c,b,view,String.Format(BorrowText(c,BorrowTextUsedUpToast),itemName,FormatHolderNames(c,partyHolders)));
    return;
   }
   if(!(bool)c.CanHaveItem.Invoke(charController,new object[]{selectedChar,itemDef,false}))return;

   var listType=typeof(List<>).MakeGenericType(c.ListItemType);
   var modalItems=(IList)Activator.CreateInstance(listType);
   for(int i=0;i<idleHolders.Count;i++){
    var holder=idleHolders[i];
    var entry=c.ListItemCtor.Invoke(null);
    c.ListItemItem.SetValue(entry,c.CharIdGetter.Invoke(holder,null));
    c.ListItemText.SetValue(entry,FormatBorrowHolderLabel(c,holder,itemId));
    c.ListItemEnabled.SetValue(entry,true);
    modalItems.Add(entry);
   }

   string body=String.Format(BorrowText(c,BorrowTextBody),itemName,selectedName);
   var choreographer=c.StateChoreographerGetter.Invoke(viewState,null);
   var onResultType=typeof(Action<>).MakeGenericType(c.ListItemType);
   var onResult=CreateSingleArgDelegate(onResultType,selected=>{
    if(selected==null||!c.IsEnabled())return;
    if(!(bool)c.ListItemEnabled.GetValue(selected))return;
    var ownerId=c.ListItemItem.GetValue(selected);
    if(ownerId==null||Equals(ownerId,selectedId))return;
    var currentCampaignState=c.CampaignStateGetter.Invoke(campaignController,null);
    if(!IsInOutpost(c,currentCampaignState))return;
    var currentOwner=FindCharacter(c,currentCampaignState,ownerId);
    var currentRecipient=FindCharacter(c,currentCampaignState,selectedId);
    if(currentOwner==null||currentRecipient==null||!IsCreatedCharacter(c,currentOwner)||!IsCreatedCharacter(c,currentRecipient))return;
    if(Convert.ToInt32(c.CharPartyState.GetValue(currentOwner))!=c.PartyRemoved)return;
    if(!CanControlInView(c,view,currentRecipient))return;
    if(!CharacterOwnsItem(c,currentOwner,itemId))return;
    if(!(bool)c.CanHaveItem.Invoke(charController,new object[]{currentRecipient,itemDef,false}))return;
    c.ChoreographerExecuteCommand.Invoke(choreographer,new object[]{
     TransferItemCommand,
     new object[]{ownerId,selectedId,itemId}
    });
    c.PlayTransferSound();
    string ownerName=(string)c.CharName.GetValue(currentOwner)??String.Empty;
    ShowBorrowToast(c,b,view,String.Format(BorrowText(c,BorrowTextSuccessToast),itemName,ownerName));
   });

   var modal=c.GenericListModalCtor.Invoke(new object[]{
    BorrowText(c,BorrowTextTitle),
    body,
    modalItems,
    0,
    BorrowText(c,BorrowTextConfirm),
    Text(c,TextCancel),
    onResult,
    true,
    1
   });
   c.ViewPushState.Invoke(view,new object[]{modal,true});
  }
 }
}
