using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using HarmonyLib;

namespace FrosthavenLan {
 public static partial class LanItemTransfer {
  public const string TransferItemCommand="Campaign.Character.LanTransferItem";
  static Contract active;
  [ThreadStatic] static object activeEditViewShow;

  static readonly Dictionary<string,string[]> Copy=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase){
   {"en",new[]{"Transfer item","Transfer Item","Transfer \"{0}\" from {1} to another character:","Transfer \"{0}\" from {1} to another character (will be unequipped and placed in their inventory):","Transfer","Cancel","Close","Roster","Already owned"}},
   {"de",new[]{"Gegenstand übertragen","Gegenstand übertragen","„{0}“ von {1} an einen anderen Charakter übertragen:","„{0}“ von {1} an einen anderen Charakter übertragen (wird abgelegt und ins Inventar gelegt):","Übertragen","Abbrechen","Schließen","Reserve","Bereits im Besitz"}},
   {"fr",new[]{"Transférer l’objet","Transférer l’objet","Transférer « {0} » de {1} vers un autre personnage :","Transférer « {0} » de {1} vers un autre personnage (sera déséquipé et placé dans son inventaire) :","Transférer","Annuler","Fermer","Réserve","Déjà possédé"}},
   {"it",new[]{"Trasferisci oggetto","Trasferisci oggetto","Trasferisci \"{0}\" da {1} a un altro personaggio:","Trasferisci \"{0}\" da {1} a un altro personaggio (verrà rimosso dall’equipaggiamento e messo nell’inventario):","Trasferisci","Annulla","Chiudi","Riserva","Già posseduto"}},
   {"es",new[]{"Transferir objeto","Transferir objeto","Transferir \"{0}\" de {1} a otro personaje:","Transferir \"{0}\" de {1} a otro personaje (se desequipará y pasará a su inventario):","Transferir","Cancelar","Cerrar","Reserva","Ya lo posee"}},
   {"pt",new[]{"Transferir item","Transferir item","Transferir \"{0}\" de {1} para outro personagem:","Transferir \"{0}\" de {1} para outro personagem (será desequipado e colocado no inventário):","Transferir","Cancelar","Fechar","Reserva","Já possui"}},
   {"hu",new[]{"Tárgy átadása","Tárgy átadása","„{0}” átadása {1} karaktertől egy másik karakternek:","„{0}” átadása {1} karaktertől egy másik karakternek (levételre kerül és a felszerelésébe kerül):","Átadás","Mégse","Bezárás","Tartalék","Már birtokolja"}},
   {"ru",new[]{"Передать предмет","Передать предмет","Передать «{0}» от {1} другому персонажу:","Передать «{0}» от {1} другому персонажу (предмет будет снят и помещён в его инвентарь):","Передать","Отмена","Закрыть","Резерв","Уже есть"}},
   {"zh-CN",new[]{"转移装备","转移装备","将「{0}」从 {1} 转移给其他角色：","将「{0}」从 {1} 转移给其他角色（将自动卸下并放入对方背包）：","转移","取消","关闭","待命","已拥有"}},
   {"zh-TW",new[]{"轉移裝備","轉移裝備","將「{0}」從 {1} 轉移給其他角色：","將「{0}」從 {1} 轉移給其他角色（將自動卸下並放入對方背包）：","轉移","取消","關閉","待命","已擁有"}},
   {"ja",new[]{"アイテムを譲渡","アイテムを譲渡","「{0}」を {1} から別のキャラクターに渡します：","「{0}」を {1} から別のキャラクターに渡します（装備を解除して所持品に入れます）：","渡す","キャンセル","閉じる","控え","所持済み"}},
   {"ko",new[]{"아이템 전달","아이템 전달","\"{0}\"을(를) {1}에서 다른 캐릭터에게 전달합니다:","\"{0}\"을(를) {1}에서 다른 캐릭터에게 전달합니다(장착이 해제되고 소지품에 들어갑니다):","전달","취소","닫기","대기","이미 보유"}},
  };

  const int TextHint=0;
  const int TextTitle=1;
  const int TextBody=2;
  const int TextBodyEquipped=3;
  const int TextConfirm=4;
  const int TextCancel=5;
  const int TextClose=6;
  const int TextRoster=7;
  const int TextAlreadyOwned=8;

  sealed class BoundState {
   internal Delegate InventoryRightClick;
   internal Delegate EquipmentRightClick;
  }

  sealed class Contract {
   internal readonly Func<bool> IsEnabled;
   internal readonly Action<string> Diagnostic;
   internal readonly ConditionalWeakTable<object,BoundState> BoundStates=new ConditionalWeakTable<object,BoundState>();

   // Rule layer
   internal readonly Type CharacterIdType, ItemIdType, ListItemType, GenericListModalType;
   internal readonly MethodInfo ExecuteMultiplayerCommand, PostProcessCampaignCommand, IsValidPlayer, GetSlotForCharacter;
   internal readonly MethodInfo MpCampaignControllerGetter, MpGameStateGetter, MpDefRepoGetter;
   internal readonly MethodInfo CommandPlayerIdGetter, CommandGetData;
   internal readonly FieldInfo CommandName, MpPlayers;
   internal readonly ConstructorInfo MpResultCtor;
   internal readonly MethodInfo SlotIsValidGetter;
   internal readonly MethodInfo CampaignStateGetter, CampaignDefRepoGetter, CampaignCharControllerGetter;
   internal readonly MethodInfo CampaignBeginResult, CampaignNotify, CampaignEndResult;
   internal readonly FieldInfo CampaignOutpost, CampaignAllCharacters;
   internal readonly MethodInfo CampaignActiveCharactersGetter, CampaignTravelStateGetter, CampaignHasUnresolvedAttack;
   internal readonly MethodInfo OutpostPhaseGetter;
   internal readonly FieldInfo DefRepoItems;
   internal readonly MethodInfo CanHaveItem, UpdatePersonalQuest, EnsureSmallItemLimit, MaxOneHandSlots, UnequipItem;
   internal readonly MethodInfo CharIdGetter, CharEquippedItemsGetter, CharClassDefGetter;
   internal readonly FieldInfo CharName, CharPartyState, CharEquippedItemIds, CharTuckedItemIds;
   internal readonly FieldInfo ClassDefName, ClassDefClassName;
   internal readonly FieldInfo ItemDefId, ItemDefName, ItemDefNameLocKey, ItemDefType;
   internal readonly ConstructorInfo LoseItemEventCtor, GainItemEventCtor, GameExceptionCtor, MultiplayerExceptionCtor;
   internal readonly FieldInfo LoseEventChar, LoseEventItem, LoseEventSource;
   internal readonly FieldInfo GainEventChar, GainEventItem, GainEventSource;
   internal readonly MethodInfo PlayerOwnsCharacter, PlayerOwnsCharacterById, GetSlotOwner;
   internal readonly int DowntimePhase, WaitingInOutpost, PartyInParty, PartyRemoved, OneHandWeaponType, TwoHandWeaponType;

   // UI layer
   internal readonly MethodInfo StateViewGetter, StateChoreographerGetter;
   internal readonly MethodInfo ViewGameControllerGetter, ViewMpControllerGetter, ViewSelectedCharGetter;
   internal readonly MethodInfo ViewIsSoloGetter, ViewPlayerIdGetter, ViewPushState, ViewCurrentModalGetter;
   internal readonly MethodInfo ChoreographerExecuteCommand;
   internal readonly MethodInfo EquipViewOnShow, EquipViewInvTooltip, EquipViewEquipTooltip;
   internal readonly FieldInfo EquipViewInvInteractions, EquipViewEquipInteractions;
   internal readonly Type EditViewType;
   internal readonly MethodInfo EditViewOnShow, EditViewInvTooltip, EditViewEquipTooltip;
   internal readonly FieldInfo EditViewInvInteractions, EditViewEquipInteractions, EditViewReadOnly, EditViewDontRefresh, EditViewOverrideCharDto, CharDtoId;
   internal readonly MethodInfo OutpostInvInit;
   internal readonly FieldInfo OutpostInvParamsTooltip, OutpostInvParamsInteractions;
   internal readonly MethodInfo ShopViewOnShow, ShopViewInvTooltip, ShopViewEquipTooltip;
   internal readonly FieldInfo ShopViewInvInteractions, ShopViewEquipInteractions;
   internal readonly MethodInfo CraftViewOnShow, CraftViewInvTooltip;
   internal readonly FieldInfo CraftViewInvInteractions;
   internal readonly MethodInfo EquipContainerInit, EquipContainerOnRightClick, EquipSlotDataGetter;
   internal readonly FieldInfo EquipContainerInteractions, EquipContainerSlots, EquipContainerSmallItems, EquipSlotOnRightClick;
   internal readonly FieldInfo InvOnRightClick, EquipOnRightClick;
   internal readonly MethodInfo ItemElementItemIdGetter, ItemElementItemDataGetter, ItemElementIsEmptyGetter;
   internal readonly FieldInfo ItemDtoId, ItemDtoNameLocalized;
   internal readonly FieldInfo TooltipParamsData, TooltipDataHints, TooltipHintText, TooltipHintIsAction;
   internal readonly Type TooltipHintType;
   internal readonly MethodInfo GetActionIconFormat;
   internal readonly object RightClickInteraction;
   internal readonly ConstructorInfo GenericListModalCtor, ListItemCtor;
   internal readonly FieldInfo ListItemItem, ListItemText, ListItemEnabled;
   internal readonly MethodInfo GloomGetTranslation;
   internal readonly PropertyInfo CurrentLanguageCodeProp;
   internal readonly PropertyInfo UiInfoToolsInstanceProp;
   internal readonly FieldInfo UiInfoToolsAudioField;
   internal readonly MethodInfo AudioPlaySound;

   internal Contract(Assembly game,Func<bool> isEnabled,Action<string> diagnostic){
    IsEnabled=isEnabled;
    Diagnostic=diagnostic;

    var mapView=game.GetType("FHGUI.FHMapView",true);
    var mapViewState=game.GetType("FHGUI.FHMapViewState",true);
    var equipView=game.GetType("FHGUI.States.CharacterEquipmentViewState",true);

    ViewGameControllerGetter=RequireGetter(mapView,"GameController");
    ViewMpControllerGetter=RequireGetter(mapView,"MultiplayerGameController");
    ViewSelectedCharGetter=RequireGetter(mapView,"SelectedCharacter");
    ViewIsSoloGetter=RequireGetter(mapView,"IsSoloGame",typeof(bool));
    ViewPlayerIdGetter=RequireGetter(mapView,"PlayerID");
    ViewPushState=RequireExactMethod(mapView,"PushState",typeof(void),mapViewState,typeof(bool));
    var currentModalProp=AccessTools.Property(mapView,"CurrentModalState");
    ViewCurrentModalGetter=currentModalProp==null?null:currentModalProp.GetGetMethod(true);

    var mpControllerType=ViewMpControllerGetter.ReturnType;
    var campaignControllerType=ViewGameControllerGetter.ReturnType;
    var charType=ViewSelectedCharGetter.ReturnType;
    var playerIdType=ViewPlayerIdGetter.ReturnType;

    ExecuteMultiplayerCommand=RequireMethod(mpControllerType,"ExecuteCommand",1,null);
    var mpCommandType=ExecuteMultiplayerCommand.GetParameters()[0].ParameterType;
    var mpResultType=ExecuteMultiplayerCommand.ReturnType;
    MpCampaignControllerGetter=RequireGetter(mpControllerType,"CampaignController",campaignControllerType);
    MpGameStateGetter=RequireGetter(mpControllerType,"GameState");
    MpDefRepoGetter=RequireGetter(mpControllerType,"DefRepository");
    IsValidPlayer=RequireExactMethod(mpControllerType,"IsValidPlayer",typeof(void),playerIdType);
    GetSlotForCharacter=RequireExactMethod(mpControllerType,"GetSlotForCharacter",null,charType);
    SlotIsValidGetter=RequireGetter(GetSlotForCharacter.ReturnType,"IsValid",typeof(bool));

    var mpStateType=MpGameStateGetter.ReturnType;
    MpPlayers=RequireField(mpStateType,"Players");
    if(!typeof(IList).IsAssignableFrom(MpPlayers.FieldType))
     throw new NotSupportedException("Unsupported MultiplayerGameState.Players type");

    var defRepoType=MpDefRepoGetter.ReturnType;
    CommandName=RequireField(mpCommandType,"Name",typeof(string));
    CommandPlayerIdGetter=RequireGetter(mpCommandType,"PlayerID",playerIdType);
    CommandGetData=RequireExactMethod(mpCommandType,"GetData",typeof(object),defRepoType,typeof(Type),typeof(int));

    CampaignStateGetter=RequireGetter(campaignControllerType,"State");
    CampaignDefRepoGetter=RequireGetter(campaignControllerType,"DefRepository",defRepoType);
    CampaignCharControllerGetter=RequireGetter(campaignControllerType,"CharacterController");
    CampaignBeginResult=RequireExactMethod(campaignControllerType,"BeginResult",typeof(void));
    CampaignEndResult=RequireExactMethod(campaignControllerType,"EndResult",null);
    var campaignResultType=CampaignEndResult.ReturnType;
    CampaignNotify=RequireMethod(campaignControllerType,"Notify",1,typeof(void));
    var campaignEventType=CampaignNotify.GetParameters()[0].ParameterType;

    PostProcessCampaignCommand=RequireExactMethod(mpControllerType,"PostProcessCampaignCommand",typeof(void),campaignResultType,mpCommandType);
    MpResultCtor=mpResultType.GetConstructor(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,null,new[]{campaignResultType,playerIdType},null);
    if(MpResultCtor==null)throw new NotSupportedException("Missing MultiplayerGameController.Result(CampaignResult, PlayerID) ctor");

    var campaignStateType=CampaignStateGetter.ReturnType;
    CampaignOutpost=RequireField(campaignStateType,"Outpost");
    CampaignAllCharacters=RequireField(campaignStateType,"AllCharacters");
    if(!typeof(IList).IsAssignableFrom(CampaignAllCharacters.FieldType))
     throw new NotSupportedException("Unsupported CampaignState.AllCharacters type");
    CampaignActiveCharactersGetter=RequireGetter(campaignStateType,"ActiveCharacters");
    CampaignTravelStateGetter=RequireGetter(campaignStateType,"PartyTravelState");
    if(!CampaignTravelStateGetter.ReturnType.IsEnum)
     throw new NotSupportedException("Unsupported CampaignState.PartyTravelState enum");
    WaitingInOutpost=Convert.ToInt32(Enum.Parse(CampaignTravelStateGetter.ReturnType,"WaitingInOutpost"));
    CampaignHasUnresolvedAttack=AccessTools.Method(campaignStateType,"HasUnresolvedAttack",Type.EmptyTypes);

    OutpostPhaseGetter=RequireGetter(CampaignOutpost.FieldType,"Phase");
    if(!OutpostPhaseGetter.ReturnType.IsEnum)
     throw new NotSupportedException("Unsupported OutpostState.Phase enum");
    DowntimePhase=Convert.ToInt32(Enum.Parse(OutpostPhaseGetter.ReturnType,"Downtime"));

    DefRepoItems=RequireField(defRepoType,"Items");
    if(!typeof(IDictionary).IsAssignableFrom(DefRepoItems.FieldType))
     throw new NotSupportedException("Unsupported DefRepository.Items dictionary");

    var charControllerType=CampaignCharControllerGetter.ReturnType;
    CharIdGetter=RequireGetter(charType,"ID");
    CharacterIdType=CharIdGetter.ReturnType;
    CharName=RequireField(charType,"Name",typeof(string));
    CharPartyState=RequireField(charType,"PartyState");
    if(!CharPartyState.FieldType.IsEnum)
     throw new NotSupportedException("Unsupported CharacterState.PartyState enum");
    PartyInParty=Convert.ToInt32(Enum.Parse(CharPartyState.FieldType,"InParty"));
    PartyRemoved=Convert.ToInt32(Enum.Parse(CharPartyState.FieldType,"Removed"));
    CharEquippedItemIds=RequireField(charType,"EquipedItemIDs");
    CharTuckedItemIds=RequireField(charType,"TuckedItemIDs");
    if(!typeof(IList).IsAssignableFrom(CharEquippedItemIds.FieldType)||!typeof(IList).IsAssignableFrom(CharTuckedItemIds.FieldType))
     throw new NotSupportedException("Unsupported CharacterState item ID lists");
    CharEquippedItemsGetter=RequireGetter(charType,"EquipedItems");
    var classDefProp=AccessTools.Property(charType,"ClassDef");
    CharClassDefGetter=classDefProp==null?null:classDefProp.GetGetMethod(true);
    if(CharClassDefGetter!=null){
     ClassDefName=AccessTools.Field(CharClassDefGetter.ReturnType,"Name");
     ClassDefClassName=AccessTools.Field(CharClassDefGetter.ReturnType,"ClassName");
    }

    var itemDefType=ElementType(CharEquippedItemsGetter.ReturnType);
    if(itemDefType==null)throw new NotSupportedException("Unsupported CharacterState.EquipedItems type");
    ItemDefId=RequireField(itemDefType,"ID");
    ItemIdType=ItemDefId.FieldType;
    ItemDefName=RequireField(itemDefType,"Name",typeof(string));
    ItemDefNameLocKey=AccessTools.Field(itemDefType,"NameLocKey");
    ItemDefType=RequireField(itemDefType,"Type");
    if(!ItemDefType.FieldType.IsEnum)throw new NotSupportedException("Unsupported ItemDef.Type enum");
    OneHandWeaponType=Convert.ToInt32(Enum.Parse(ItemDefType.FieldType,"OneHandWeapon"));
    TwoHandWeaponType=Convert.ToInt32(Enum.Parse(ItemDefType.FieldType,"TwoHandWeapon"));

    CanHaveItem=RequireExactMethod(charControllerType,"CanHaveItem",typeof(bool),charType,itemDefType,typeof(bool));
    UpdatePersonalQuest=RequireExactMethod(charControllerType,"Action_UpdatePersonalQuest",typeof(void),charType);
    EnsureSmallItemLimit=RequireExactMethod(charControllerType,"Action_EnsureSmallItemLimit",typeof(void),charType);
    MaxOneHandSlots=AccessTools.DeclaredMethod(charControllerType,"GetMaxOneHandSlots",new[]{charType});
    UnequipItem=AccessTools.DeclaredMethod(charControllerType,"Action_UnequipItem",new[]{charType,itemDefType});

    var loseEventType=campaignEventType.GetNestedType("CharacterLoseItem",BindingFlags.Public|BindingFlags.NonPublic);
    var gainEventType=campaignEventType.GetNestedType("CharacterGainItem",BindingFlags.Public|BindingFlags.NonPublic);
    if(loseEventType==null||gainEventType==null)
     throw new NotSupportedException("Missing CharacterLoseItem/CharacterGainItem campaign event types");
    LoseItemEventCtor=RequireDefaultCtor(loseEventType);
    GainItemEventCtor=RequireDefaultCtor(gainEventType);
    LoseEventChar=RequireField(loseEventType,"Character",charType);
    LoseEventItem=RequireField(loseEventType,"Item",itemDefType);
    LoseEventSource=RequireField(loseEventType,"Source",typeof(string));
    GainEventChar=RequireField(gainEventType,"Character",charType);
    GainEventItem=RequireField(gainEventType,"Item",itemDefType);
    GainEventSource=RequireField(gainEventType,"Source",typeof(string));

    var fhrl=campaignControllerType.Assembly;
    var gameExType=fhrl.GetType("FHRL.FHGameException",false);
    GameExceptionCtor=gameExType==null?null:gameExType.GetConstructor(new[]{typeof(string)});
    var mpExType=fhrl.GetType("FHRL.FHMultiplayerException",false);
    MultiplayerExceptionCtor=mpExType==null?null:mpExType.GetConstructor(new[]{typeof(string)});

    var mpUtils=game.GetType("FHMultiplayerUtils",false);
    PlayerOwnsCharacterById=mpUtils==null?null:AccessTools.Method(mpUtils,"PlayerOwnsCharacter",new[]{mpControllerType,playerIdType,CharacterIdType});
    PlayerOwnsCharacter=mpUtils==null?null:AccessTools.Method(mpUtils,"PlayerOwnsCharacter",new[]{mpControllerType,playerIdType,charType});
    GetSlotOwner=mpUtils==null?null:AccessTools.Method(mpUtils,"GetSlotOwner",new[]{mpControllerType,GetSlotForCharacter.ReturnType});

    // UI layer
    StateViewGetter=RequireGetter(mapViewState,"View",mapView);
    StateChoreographerGetter=RequireGetter(mapViewState,"Choreographer");
    ChoreographerExecuteCommand=RequireExactMethod(StateChoreographerGetter.ReturnType,"ExecuteCommand",null,typeof(string),typeof(object[]));

    var itemDtoType=game.GetType("FHGUI.DTO.ItemDataDTO",true);
    ItemDtoId=RequireField(itemDtoType,"ID",ItemIdType);
    ItemDtoNameLocalized=AccessTools.Field(itemDtoType,"NameLocalized");

    EquipViewOnShow=RequireExactMethod(equipView,"OnShow",typeof(void));
    EquipViewInvTooltip=RequireExactMethod(equipView,"InventoryTooltipParams",null,itemDtoType);
    EquipViewEquipTooltip=RequireExactMethod(equipView,"EquipmentTooltipParams",null,itemDtoType);
    EquipViewInvInteractions=RequireField(equipView,"_inventoryElementInteractions");
    EquipViewEquipInteractions=RequireField(equipView,"_equipmentElementInteractions");
    InvOnRightClick=RequireField(EquipViewInvInteractions.FieldType,"OnRightClick");
    EquipOnRightClick=RequireField(EquipViewEquipInteractions.FieldType,"OnRightClick");

    var itemElementType=InvOnRightClick.FieldType.GetMethod("Invoke").GetParameters()[0].ParameterType;
    ItemElementItemIdGetter=RequireGetter(itemElementType,"ItemID",ItemIdType);
    ItemElementItemDataGetter=RequireGetter(itemElementType,"ItemData",itemDtoType);
    ItemElementIsEmptyGetter=AccessTools.Property(itemElementType,"IsEmpty")==null?null:AccessTools.Property(itemElementType,"IsEmpty").GetGetMethod(true);

    var editView=game.GetType("FHGUI.States.EditCharacterViewState",false);
    if(editView!=null){
     EditViewType=editView;
     EditViewOnShow=AccessTools.Method(editView,"OnShow",Type.EmptyTypes);
     EditViewInvTooltip=AccessTools.Method(editView,"InventoryTooltipParams",new[]{itemDtoType});
     EditViewEquipTooltip=AccessTools.Method(editView,"EquipmentTooltipParams",new[]{itemDtoType});
     EditViewInvInteractions=AccessTools.Field(editView,"_heroInventoryElementInteractions");
     EditViewEquipInteractions=AccessTools.Field(editView,"_equipmentElementInteractions");
     EditViewReadOnly=AccessTools.Field(editView,"_readOnly");
     EditViewDontRefresh=AccessTools.Field(editView,"_dontRefresh");
     EditViewOverrideCharDto=AccessTools.Field(editView,"_overrideCharacterDTO");
     if(EditViewOverrideCharDto!=null)
      CharDtoId=AccessTools.Field(EditViewOverrideCharDto.FieldType,"CharacterID");
    }

    var outpostInv=game.GetType("FHGUI.Modules.OutpostInventoryViewModule",false);
    if(outpostInv!=null){
     OutpostInvInit=AccessTools.Method(outpostInv,"Init");
     if(OutpostInvInit!=null&&OutpostInvInit.GetParameters().Length==1){
      var paramsType=OutpostInvInit.GetParameters()[0].ParameterType;
      OutpostInvParamsTooltip=AccessTools.Field(paramsType,"TooltipParams");
      OutpostInvParamsInteractions=AccessTools.Field(paramsType,"ElementInteractionEvents");
     } else {
      OutpostInvInit=null;
     }
    }

    var shopView=game.GetType("FHGUI.States.ShopViewState",false);
    if(shopView!=null){
     ShopViewOnShow=AccessTools.Method(shopView,"OnShow",Type.EmptyTypes);
     ShopViewInvTooltip=AccessTools.Method(shopView,"GetInventoryTooltipParams",new[]{itemDtoType});
     ShopViewEquipTooltip=AccessTools.Method(shopView,"EquipmentTooltipData",new[]{itemDtoType});
     ShopViewInvInteractions=AccessTools.Field(shopView,"_heroInventoryElementInteractions");
     ShopViewEquipInteractions=AccessTools.Field(shopView,"_equipmentElementInteractions");
    }

    var craftView=game.GetType("FHGUI.States.CraftingViewState",false);
    if(craftView!=null){
     CraftViewOnShow=AccessTools.Method(craftView,"OnShow",Type.EmptyTypes);
     CraftViewInvTooltip=AccessTools.Method(craftView,"InventoryTooltipParams",new[]{itemDtoType});
     CraftViewInvInteractions=AccessTools.Field(craftView,"_heroInventoryElementInteractions");
    }

    var equipContainer=game.GetType("FHGUI.Elements.UIEquipmentContainerElement",false);
    var equipSlot=game.GetType("FHGUI.Modules.UIOutpostEquipmentItemElement",false);
    if(equipContainer!=null&&equipSlot!=null){
     EquipContainerInit=AccessTools.Method(equipContainer,"Init");
     EquipContainerOnRightClick=AccessTools.Method(equipContainer,"OnRightClick",new[]{equipSlot});
     EquipContainerInteractions=AccessTools.Field(equipContainer,"_interactionEvents");
     EquipContainerSlots=AccessTools.Field(equipContainer,"_equipmentSlots");
     EquipContainerSmallItems=AccessTools.Field(equipContainer,"_smallItems");
     var slotDataProp=AccessTools.Property(equipSlot,"Data");
     EquipSlotDataGetter=slotDataProp==null?null:slotDataProp.GetGetMethod(true);
     EquipSlotOnRightClick=AccessTools.Field(equipSlot,"_onRightClick");
    }

    var tooltipParamsType=EquipViewInvTooltip.ReturnType;
    TooltipParamsData=RequireField(tooltipParamsType,"Data");
    TooltipDataHints=RequireField(TooltipParamsData.FieldType,"Hints");
    TooltipHintType=TooltipDataHints.FieldType.GetElementType();
    if(TooltipHintType==null)throw new NotSupportedException("Unsupported ItemTooltipData.Hints array type");
    TooltipHintText=RequireField(TooltipHintType,"Text",typeof(string));
    TooltipHintIsAction=RequireField(TooltipHintType,"IsAction",typeof(bool));

    var formattingType=game.GetType("FHGUI.FHUILocFormatting",false);
    var interactionType=game.GetType("FHGUI.FHInputEventElement+UserInteractionType",false);
    if(formattingType!=null&&interactionType!=null&&interactionType.IsEnum){
     GetActionIconFormat=AccessTools.Method(formattingType,"GetActionIconFormat",new[]{interactionType});
     if(Enum.IsDefined(interactionType,"RightClick"))
      RightClickInteraction=Enum.Parse(interactionType,"RightClick");
    }

    GenericListModalType=game.GetType("FHGUI.States.GenericListModalViewState",true);
    ListItemType=GenericListModalType.GetNestedType("ListItem",BindingFlags.Public|BindingFlags.NonPublic);
    if(ListItemType==null)throw new NotSupportedException("Missing GenericListModalViewState.ListItem");
    ListItemCtor=RequireDefaultCtor(ListItemType);
    ListItemItem=RequireField(ListItemType,"Item",typeof(object));
    ListItemText=RequireField(ListItemType,"Text",typeof(string));
    ListItemEnabled=RequireField(ListItemType,"Enabled",typeof(bool));
    var itemsEnumType=typeof(IEnumerable<>).MakeGenericType(ListItemType);
    var onResultType=typeof(Action<>).MakeGenericType(ListItemType);
    GenericListModalCtor=GenericListModalType.GetConstructor(
     BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,
     null,
     new[]{typeof(string),typeof(string),itemsEnumType,typeof(int),typeof(string),typeof(string),onResultType,typeof(bool),typeof(int)},
     null
    );
    if(GenericListModalCtor==null)
     throw new NotSupportedException("Missing GenericListModalViewState 9-argument constructor");

    var gloomLoc=game.GetType("GLOOM.LocalizationManager",false);
    if(gloomLoc!=null){
     foreach(var m in gloomLoc.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static)){
      if(m.Name=="GetTranslation"&&m.ReturnType==typeof(string)&&m.GetParameters().Length>=1&&m.GetParameters()[0].ParameterType==typeof(string)){
       GloomGetTranslation=m;
       break;
      }
     }
    }
    var i2Loc=game.GetType("I2.Loc.LocalizationManager",false);
    CurrentLanguageCodeProp=i2Loc==null?null:i2Loc.GetProperty("CurrentLanguageCode",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static);

    var uiInfoTools=game.GetType("UIInfoTools",false);
    if(uiInfoTools!=null){
     UiInfoToolsInstanceProp=uiInfoTools.GetProperty("Instance",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static);
     UiInfoToolsAudioField=AccessTools.Field(uiInfoTools,"itemUnequipAudioItem");
    }
    var audioUtils=game.GetType("AudioControllerUtils",false);
    AudioPlaySound=audioUtils==null?null:AccessTools.Method(audioUtils,"PlaySound",new[]{typeof(string),typeof(bool)});
   }

   internal Exception CreateGameException(string message){
    return GameExceptionCtor!=null?(Exception)GameExceptionCtor.Invoke(new object[]{message}):new InvalidOperationException(message);
   }

   internal Exception CreateMultiplayerException(string message){
    return MultiplayerExceptionCtor!=null?(Exception)MultiplayerExceptionCtor.Invoke(new object[]{message}):CreateGameException(message);
   }

   internal string CurrentLanguage(){
    if(CurrentLanguageCodeProp==null)return "en";
    try { return (string)CurrentLanguageCodeProp.GetValue(null,null)??"en"; }
    catch { return "en"; }
   }

   internal string TranslateKey(string key){
    if(String.IsNullOrEmpty(key)||GloomGetTranslation==null)return null;
    try {
     var ps=GloomGetTranslation.GetParameters();
     var args=new object[ps.Length];
     args[0]=key;
     if(ps.Length>1)args[1]=true; // fixForRTL
     if(ps.Length>2)args[2]=0; // maxLineLengthForRTL
     if(ps.Length>3)args[3]=true; // ignoreRTLnumbers
     if(ps.Length>4)args[4]=false; // applyParameters
     if(ps.Length>5)args[5]=null; // localParametersRoot
     if(ps.Length>6)args[6]=null; // overrideLanguage
     if(ps.Length>7)args[7]=false; // skipWarnings
     if(ps.Length>8)args[8]=false; // useDefaultIfMissing
     if(ps.Length>9)args[9]=true; // returnNullIfNotFound
     var result=(string)GloomGetTranslation.Invoke(null,args);
     return String.IsNullOrWhiteSpace(result)?null:result;
    } catch {
     return null;
    }
   }

   internal string FormatHint(string text){
    string icon=null;
    if(GetActionIconFormat!=null&&RightClickInteraction!=null){
     try { icon=(string)GetActionIconFormat.Invoke(null,new[]{RightClickInteraction}); }
     catch { icon=null; }
    }
    return String.IsNullOrEmpty(icon)?text:icon+" "+text;
   }

   internal void PlayTransferSound(){
    if(UiInfoToolsInstanceProp==null||UiInfoToolsAudioField==null||AudioPlaySound==null)return;
    try {
     var instance=UiInfoToolsInstanceProp.GetValue(null,null);
     if(instance==null)return;
     var audio=(string)UiInfoToolsAudioField.GetValue(instance);
     if(!String.IsNullOrEmpty(audio))AudioPlaySound.Invoke(null,new object[]{audio,false});
    } catch {
     // Audio feedback is non-critical.
    }
   }
  }

  public static string ResolveLanguage(string code){
   code=code??"en";
   if(Copy.ContainsKey(code))return code;
   if(code.StartsWith("zh",StringComparison.OrdinalIgnoreCase))
    return code.IndexOf("Hant",StringComparison.OrdinalIgnoreCase)>=0||code.EndsWith("HK",StringComparison.OrdinalIgnoreCase)||code.EndsWith("MO",StringComparison.OrdinalIgnoreCase)||code.EndsWith("CHT",StringComparison.OrdinalIgnoreCase)?"zh-TW":"zh-CN";
   string language=code.Split('-')[0];
   return Copy.ContainsKey(language)?language:"en";
  }

  static string Text(Contract contract,int index){
   return Copy[ResolveLanguage(contract.CurrentLanguage())][index];
  }

  static Type ElementType(Type sequence){
   if(!typeof(IEnumerable).IsAssignableFrom(sequence))return null;
   if(sequence.IsGenericType&&sequence.GetGenericTypeDefinition()==typeof(IEnumerable<>))
    return sequence.GetGenericArguments()[0];
   foreach(var iface in sequence.GetInterfaces()){
    if(iface.IsGenericType&&iface.GetGenericTypeDefinition()==typeof(IEnumerable<>))
     return iface.GetGenericArguments()[0];
   }
   return null;
  }

  static MethodInfo RequireGetter(Type owner,string name,Type returnType=null){
   var prop=AccessTools.Property(owner,name);
   var getter=prop==null?null:prop.GetGetMethod(true);
   if(getter==null||getter.IsStatic||getter.GetParameters().Length!=0||(returnType!=null&&getter.ReturnType!=returnType))
    throw new NotSupportedException("Unsupported instance getter: "+owner.FullName+"."+name);
   return getter;
  }

  static MethodInfo RequireMethod(Type owner,string name,int parameterCount,Type returnType){
   var method=AccessTools.Method(owner,name);
   if(method==null||method.IsStatic||method.GetParameters().Length!=parameterCount||(returnType!=null&&method.ReturnType!=returnType))
    throw new NotSupportedException("Unsupported instance method: "+owner.FullName+"."+name);
   return method;
  }

  static MethodInfo RequireExactMethod(Type owner,string name,Type returnType,params Type[] parameters){
   var method=AccessTools.Method(owner,name,parameters);
   if(method==null||method.IsStatic||(returnType!=null&&method.ReturnType!=returnType))
    throw new NotSupportedException("Unsupported instance method: "+owner.FullName+"."+name);
   return method;
  }

  static FieldInfo RequireField(Type owner,string name,Type type=null){
   var field=AccessTools.Field(owner,name);
   if(field==null||field.IsStatic||(type!=null&&field.FieldType!=type))
    throw new NotSupportedException("Unsupported instance field: "+owner.FullName+"."+name);
   return field;
  }

  static ConstructorInfo RequireDefaultCtor(Type type){
   var ctor=type.GetConstructor(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,null,Type.EmptyTypes,null);
   if(ctor==null)throw new NotSupportedException("Missing default constructor: "+type.FullName);
   return ctor;
  }

  static Delegate CreateSingleArgDelegate(Type delegateType,Action<object> handler){
   var invoke=delegateType.GetMethod("Invoke");
   var param=Expression.Parameter(invoke.GetParameters()[0].ParameterType,"arg");
   var body=Expression.Invoke(Expression.Constant(handler),Expression.Convert(param,typeof(object)));
   return Expression.Lambda(delegateType,body,param).Compile();
  }

  internal static void Install(Harmony harmony,Assembly game,Func<bool> isEnabled,Action<string> diagnostic){
   active=null;
   try {
    var contract=new Contract(game,isEnabled,diagnostic);
    active=contract;
    var header=game.GetType("MainHeaderModule",false);
    if(header!=null){
     try {
      harmony.Patch(AccessTools.DeclaredMethod(header,"Init"),postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterHeaderInit"));
     } catch(Exception error){ diagnostic("Resource clicks unavailable: "+error); }
    }
    InstallEnhancementReset(harmony,game,diagnostic);
    InstallItemBorrow(harmony,game,contract,diagnostic);
    harmony.Patch(contract.ExecuteMultiplayerCommand,prefix:new HarmonyMethod(typeof(LanItemTransfer),"BeforeExecuteCommand"));
    harmony.Patch(contract.EquipViewOnShow,prefix:new HarmonyMethod(typeof(LanItemTransfer),"BeforeEquipmentViewShow"));
    harmony.Patch(contract.EquipViewInvTooltip,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterTooltipParams"));
    harmony.Patch(contract.EquipViewEquipTooltip,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterTooltipParams"));
    if(contract.EditViewOnShow!=null&&contract.EditViewInvInteractions!=null&&contract.EditViewEquipInteractions!=null){
     harmony.Patch(
      contract.EditViewOnShow,
      prefix:new HarmonyMethod(typeof(LanItemTransfer),"BeforeEditViewShow"),
      finalizer:new HarmonyMethod(typeof(LanItemTransfer),"FinalizeEditViewShow")
     );
     if(contract.EditViewInvTooltip!=null)
      harmony.Patch(contract.EditViewInvTooltip,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterTooltipParams"));
     if(contract.EditViewEquipTooltip!=null)
      harmony.Patch(contract.EditViewEquipTooltip,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterTooltipParams"));
     if(contract.OutpostInvInit!=null&&contract.OutpostInvParamsTooltip!=null&&contract.OutpostInvParamsInteractions!=null)
      harmony.Patch(contract.OutpostInvInit,prefix:new HarmonyMethod(typeof(LanItemTransfer),"BeforeOutpostInventoryInit"));
    }
    if(contract.ShopViewOnShow!=null&&contract.ShopViewInvInteractions!=null&&contract.ShopViewEquipInteractions!=null){
     harmony.Patch(contract.ShopViewOnShow,prefix:new HarmonyMethod(typeof(LanItemTransfer),"BeforeShopViewShow"));
     if(contract.ShopViewInvTooltip!=null)
      harmony.Patch(contract.ShopViewInvTooltip,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterTooltipParams"));
     if(contract.ShopViewEquipTooltip!=null)
      harmony.Patch(contract.ShopViewEquipTooltip,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterTooltipParams"));
    }
    if(contract.CraftViewOnShow!=null&&contract.CraftViewInvInteractions!=null){
     harmony.Patch(contract.CraftViewOnShow,prefix:new HarmonyMethod(typeof(LanItemTransfer),"BeforeCraftViewShow"));
     if(contract.CraftViewInvTooltip!=null)
      harmony.Patch(contract.CraftViewInvTooltip,postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterTooltipParams"));
    }
    if(contract.EquipContainerInit!=null&&contract.EquipContainerOnRightClick!=null&&contract.EquipContainerInteractions!=null
     &&contract.EquipContainerSlots!=null&&contract.EquipContainerSmallItems!=null&&contract.EquipSlotDataGetter!=null
     &&contract.EquipSlotOnRightClick!=null){
     var initParams=contract.EquipContainerInit.GetParameters();
     var equipPrefix=initParams.Length==7&&initParams[6].ParameterType==contract.EquipViewEquipInteractions.FieldType
      ?new HarmonyMethod(typeof(LanItemTransfer),"BeforeEquipmentContainerInit")
      :null;
     harmony.Patch(
      contract.EquipContainerInit,
      prefix:equipPrefix,
      postfix:new HarmonyMethod(typeof(LanItemTransfer),"AfterEquipmentContainerInit")
     );
    }
   } catch(Exception error){
    active=null;
    borrowActive=null;
    diagnostic("Character item transfer unavailable: "+error);
   }
  }

  static object InvokeUnwrapped(MethodInfo method,object instance,params object[] args){
   try {
    return method.Invoke(instance,args);
   } catch(TargetInvocationException ex){
    if(ex.InnerException!=null)ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
    throw;
   }
  }

  // Rule layer: execute atomic free item transfer in Outpost downtime.
  public static bool BeforeExecuteCommand(object __instance,object __0,ref object __result){
   var contract=active;
   if(contract==null||__instance==null||__0==null)return true;
   string cmdName;
   try {
    if(!contract.IsEnabled())return true;
    cmdName=(string)contract.CommandName.GetValue(__0);
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character item transfer disabled: "+error);
    return true;
   }
   if(cmdName==ResetEnhancementSlotCommand){
    __result=ExecuteEnhancementSlotReset(contract,__instance,__0);
    return false;
   }
   if(cmdName==ResourceCommand){
    __result=ExecuteResource(contract,__instance,__0);
    return false;
   }
   if(cmdName!=TransferItemCommand)return true;

   var defRepo=InvokeUnwrapped(contract.MpDefRepoGetter,__instance);
   var playerId=InvokeUnwrapped(contract.CommandPlayerIdGetter,__0);
   var fromId=InvokeUnwrapped(contract.CommandGetData,__0,defRepo,contract.CharacterIdType,0);
   var toId=InvokeUnwrapped(contract.CommandGetData,__0,defRepo,contract.CharacterIdType,1);
   var itemId=InvokeUnwrapped(contract.CommandGetData,__0,defRepo,contract.ItemIdType,2);

   InvokeUnwrapped(contract.IsValidPlayer,__instance,playerId);
   var campaignController=InvokeUnwrapped(contract.MpCampaignControllerGetter,__instance);
   var campaignState=InvokeUnwrapped(contract.CampaignStateGetter,campaignController);
   if(!IsInOutpost(contract,campaignState))
    throw contract.CreateGameException("Items can only be transferred during Frosthaven Outpost downtime");

   if(fromId==null||toId==null||itemId==null)
    throw contract.CreateGameException("Invalid item transfer parameters");
   if(Equals(fromId,toId))
    throw contract.CreateGameException("Cannot transfer an item to the same character");

   var fromChar=FindCharacter(contract,campaignState,fromId);
   var toChar=FindCharacter(contract,campaignState,toId);
   if(fromChar==null||toChar==null)
    throw contract.CreateGameException("Transfer character was not found");
   if(!IsCreatedCharacter(contract,fromChar)||!IsCreatedCharacter(contract,toChar))
    throw contract.CreateGameException("Items can only be transferred between created active characters");

   VerifyPlayerAuthority(contract,__instance,playerId,fromChar,fromId);

   var items=(IDictionary)contract.DefRepoItems.GetValue(defRepo);
   if(items==null||!items.Contains(itemId))
    throw contract.CreateGameException("Transfer item definition was not found");
   var itemDef=items[itemId];

   var fromTucked=(IList)contract.CharTuckedItemIds.GetValue(fromChar);
   var fromEquipped=(IList)contract.CharEquippedItemIds.GetValue(fromChar);
   bool inTucked=fromTucked.Contains(itemId);
   bool inEquipped=!inTucked&&fromEquipped.Contains(itemId);
   if(!inTucked&&!inEquipped)
    throw contract.CreateGameException("Source character does not own the requested item");

   var charController=InvokeUnwrapped(contract.CampaignCharControllerGetter,campaignController);
   InvokeUnwrapped(contract.CanHaveItem,charController,toChar,itemDef,true);

   InvokeUnwrapped(contract.CampaignBeginResult,campaignController);
   object campaignResult;
   try {
    if(inTucked)fromTucked.Remove(itemId);
    else fromEquipped.Remove(itemId);

    var toTucked=(IList)contract.CharTuckedItemIds.GetValue(toChar);
    toTucked.Add(itemId);

    var loseEvt=contract.LoseItemEventCtor.Invoke(null);
    contract.LoseEventChar.SetValue(loseEvt,fromChar);
    contract.LoseEventItem.SetValue(loseEvt,itemDef);
    contract.LoseEventSource.SetValue(loseEvt,"transfer");
    InvokeUnwrapped(contract.CampaignNotify,campaignController,loseEvt);

    var gainEvt=contract.GainItemEventCtor.Invoke(null);
    contract.GainEventChar.SetValue(gainEvt,toChar);
    contract.GainEventItem.SetValue(gainEvt,itemDef);
    contract.GainEventSource.SetValue(gainEvt,"transfer");
    InvokeUnwrapped(contract.CampaignNotify,campaignController,gainEvt);

    InvokeUnwrapped(contract.UpdatePersonalQuest,charController,fromChar);
    InvokeUnwrapped(contract.UpdatePersonalQuest,charController,toChar);
    InvokeUnwrapped(contract.EnsureSmallItemLimit,charController,fromChar);
    if(inEquipped)EnforceHandSlotLimit(contract,charController,fromChar);
   } finally {
    campaignResult=InvokeUnwrapped(contract.CampaignEndResult,campaignController);
   }

   var mpResult=contract.MpResultCtor.Invoke(new object[]{campaignResult,playerId});
   InvokeUnwrapped(contract.PostProcessCampaignCommand,__instance,campaignResult,__0);
   __result=mpResult;
   return false;
  }

  static bool DoesPlayerOwnCharacter(Contract contract,object mpController,object playerId,object character,object characterId){
   if(contract.PlayerOwnsCharacterById!=null){
    var id=characterId??InvokeUnwrapped(contract.CharIdGetter,character);
    return (bool)InvokeUnwrapped(contract.PlayerOwnsCharacterById,null,mpController,playerId,id);
   }
   if(contract.PlayerOwnsCharacter!=null)
    return (bool)InvokeUnwrapped(contract.PlayerOwnsCharacter,null,mpController,playerId,character);
   return true;
  }

  static bool IsSlotOwnedByAnyPlayer(Contract contract,object mpController,object slot){
   if(contract.GetSlotOwner==null)return true;
   return InvokeUnwrapped(contract.GetSlotOwner,null,mpController,slot)!=null;
  }

  static void VerifyPlayerAuthority(Contract contract,object mpController,object playerId,object fromChar,object fromId){
   var mpState=InvokeUnwrapped(contract.MpGameStateGetter,mpController);
   var players=(IList)contract.MpPlayers.GetValue(mpState);
   if(players==null||players.Count<=1)return;

   var slot=InvokeUnwrapped(contract.GetSlotForCharacter,mpController,fromChar);
   bool hasSlot=(bool)InvokeUnwrapped(contract.SlotIsValidGetter,slot);
   if(!hasSlot)return;
   if(DoesPlayerOwnCharacter(contract,mpController,playerId,fromChar,fromId))return;
   if(!IsSlotOwnedByAnyPlayer(contract,mpController,slot))return;
   throw contract.CreateMultiplayerException("Player does not control the source character for item transfer");
  }

  static void EnforceHandSlotLimit(Contract contract,object charController,object character){
   if(contract.MaxOneHandSlots==null||contract.UnequipItem==null)return;
   int maxHandSlots=checked((int)(uint)InvokeUnwrapped(contract.MaxOneHandSlots,charController,character)+1);
   var equipped=InvokeUnwrapped(contract.CharEquippedItemsGetter,character) as IEnumerable;
   if(equipped==null)return;
   var oneHandItems=new List<object>();
   int twoHandCount=0;
   foreach(var item in equipped){
    if(item==null)continue;
    int kind=Convert.ToInt32(contract.ItemDefType.GetValue(item));
    if(kind==contract.OneHandWeaponType)oneHandItems.Add(item);
    else if(kind==contract.TwoHandWeaponType)twoHandCount++;
   }
   int usedHandSlots=oneHandItems.Count+twoHandCount*2;
   bool unequipped=false;
   while(usedHandSlots>maxHandSlots&&oneHandItems.Count>0){
    int last=oneHandItems.Count-1;
    var item=oneHandItems[last];
    oneHandItems.RemoveAt(last);
    InvokeUnwrapped(contract.UnequipItem,charController,character,item);
    usedHandSlots--;
    unequipped=true;
   }
   if(unequipped)InvokeUnwrapped(contract.EnsureSmallItemLimit,charController,character);
  }

  static bool IsInOutpost(Contract contract,object campaignState){
   if(campaignState==null)return false;
   var outpost=contract.CampaignOutpost.GetValue(campaignState);
   if(outpost==null)return false;
   int phase=Convert.ToInt32(contract.OutpostPhaseGetter.Invoke(outpost,null));
   if(phase!=contract.DowntimePhase)return false;
   int travel=Convert.ToInt32(contract.CampaignTravelStateGetter.Invoke(campaignState,null));
   if(travel!=contract.WaitingInOutpost)return false;
   if(contract.CampaignHasUnresolvedAttack!=null&&(bool)contract.CampaignHasUnresolvedAttack.Invoke(campaignState,null))
    return false;
   return true;
  }

  static bool IsCreatedCharacter(Contract contract,object character){
   if(character==null)return false;
   int state=Convert.ToInt32(contract.CharPartyState.GetValue(character));
   return state==contract.PartyInParty||state==contract.PartyRemoved;
  }

  static object FindCharacter(Contract contract,object campaignState,object characterId){
   var all=(IList)contract.CampaignAllCharacters.GetValue(campaignState);
   if(all==null)return null;
   foreach(var c in all){
    if(c!=null&&Equals(contract.CharIdGetter.Invoke(c,null),characterId))return c;
   }
   return null;
  }

  static List<object> GetTargetCharacters(Contract contract,object campaignState,object sourceChar){
   var sourceId=contract.CharIdGetter.Invoke(sourceChar,null);
   var inParty=new List<object>();
   var roster=new List<object>();
   var activeChars=contract.CampaignActiveCharactersGetter.Invoke(campaignState,null) as IEnumerable;
   if(activeChars!=null){
    foreach(var c in activeChars){
     if(c==null||!IsCreatedCharacter(contract,c))continue;
     if(Equals(contract.CharIdGetter.Invoke(c,null),sourceId))continue;
     int state=Convert.ToInt32(contract.CharPartyState.GetValue(c));
     if(state==contract.PartyInParty)inParty.Add(c);
     else roster.Add(c);
    }
   }
   inParty.AddRange(roster);
   return inParty;
  }

  static bool CanControlInView(Contract contract,object view,object sourceChar){
   if(view==null||sourceChar==null)return false;
   if((bool)contract.ViewIsSoloGetter.Invoke(view,null))return true;
   var mpController=contract.ViewMpControllerGetter.Invoke(view,null);
   if(mpController==null)return false;
   var slot=contract.GetSlotForCharacter.Invoke(mpController,new object[]{sourceChar});
   bool hasSlot=(bool)contract.SlotIsValidGetter.Invoke(slot,null);
   if(!hasSlot)return true;
   var playerId=contract.ViewPlayerIdGetter.Invoke(view,null);
   if(DoesPlayerOwnCharacter(contract,mpController,playerId,sourceChar,null))return true;
   return !IsSlotOwnedByAnyPlayer(contract,mpController,slot);
  }

  static bool IsEditViewReadOnly(Contract contract,object viewState,object sourceChar){
   if(contract.EditViewType==null||!contract.EditViewType.IsInstanceOfType(viewState))return false;
   if(contract.EditViewReadOnly!=null&&(bool)contract.EditViewReadOnly.GetValue(viewState))return true;
   return sourceChar!=null&&Convert.ToInt32(contract.CharPartyState.GetValue(sourceChar))==contract.PartyRemoved;
  }

  static bool CanShowTransferUi(Contract contract,object viewState,out object view,out object campaignController,out object campaignState,out object sourceChar,out List<object> targets){
   view=campaignController=campaignState=sourceChar=null;
   targets=null;
   if(contract==null||viewState==null||!contract.IsEnabled())return false;
   bool isEditView=contract.EditViewType!=null&&contract.EditViewType.IsInstanceOfType(viewState);
   if(isEditView&&contract.EditViewDontRefresh!=null&&(bool)contract.EditViewDontRefresh.GetValue(viewState))return false;
   view=contract.StateViewGetter.Invoke(viewState,null);
   if(view==null)return false;
   campaignController=contract.ViewGameControllerGetter.Invoke(view,null);
   if(campaignController==null)return false;
   campaignState=contract.CampaignStateGetter.Invoke(campaignController,null);
   if(!IsInOutpost(contract,campaignState))return false;
   object overrideDto=isEditView&&contract.EditViewOverrideCharDto!=null
    ?contract.EditViewOverrideCharDto.GetValue(viewState)
    :null;
   if(overrideDto!=null){
    if(contract.CharDtoId==null)return false;
    sourceChar=FindCharacter(contract,campaignState,contract.CharDtoId.GetValue(overrideDto));
   } else {
    sourceChar=contract.ViewSelectedCharGetter.Invoke(view,null);
   }
   if(!IsCreatedCharacter(contract,sourceChar))return false;
   if(!CanControlInView(contract,view,sourceChar))return false;
   targets=GetTargetCharacters(contract,campaignState,sourceChar);
   return targets.Count>0;
  }

  static void BindInteractions(Contract contract,object viewState,object invInteractions,object equipInteractions){
   var bound=contract.BoundStates.GetOrCreateValue(viewState);
   if(invInteractions!=null){
    if(bound.InventoryRightClick==null){
     bound.InventoryRightClick=CreateSingleArgDelegate(
      contract.InvOnRightClick.FieldType,
      element=>HandleInventoryRightClick(viewState,element)
     );
    }
    EnsureDelegateAttached(contract.InvOnRightClick,invInteractions,bound.InventoryRightClick);
   }
   if(equipInteractions!=null){
    if(bound.EquipmentRightClick==null){
     bound.EquipmentRightClick=CreateSingleArgDelegate(
      contract.EquipOnRightClick.FieldType,
      itemDto=>HandleEquipmentRightClick(viewState,itemDto)
     );
    }
    EnsureDelegateAttached(contract.EquipOnRightClick,equipInteractions,bound.EquipmentRightClick);
   }
  }

  static void EnsureDelegateAttached(FieldInfo field,object target,Delegate handler){
   var current=field.GetValue(target) as Delegate;
   if(current!=null){
    foreach(var existing in current.GetInvocationList()){
     if(existing==handler)return;
    }
   }
   field.SetValue(target,Delegate.Combine(current,handler));
  }

  public static void BeforeEquipmentViewShow(object __instance){
   var contract=active;
   if(contract==null||__instance==null)return;
   try {
    if(!contract.IsEnabled())return;
    BindInteractions(
     contract,
     __instance,
     contract.EquipViewInvInteractions.GetValue(__instance),
     contract.EquipViewEquipInteractions.GetValue(__instance)
    );
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character item transfer UI disabled: "+error);
   }
  }

  public static void BeforeEditViewShow(object __instance,out object __state){
   __state=activeEditViewShow;
   var contract=active;
   if(contract==null||__instance==null)return;
   try {
    if(!contract.IsEnabled())return;
    activeEditViewShow=__instance;
    BindInteractions(
     contract,
     __instance,
     contract.EditViewInvInteractions.GetValue(__instance),
     contract.EditViewEquipInteractions.GetValue(__instance)
    );
   } catch(Exception error){
    activeEditViewShow=__state;
    active=null;
    contract.Diagnostic("Character item transfer edit UI disabled: "+error);
   }
  }

  public static void FinalizeEditViewShow(object __state){
   activeEditViewShow=__state;
  }

  public static void BeforeOutpostInventoryInit(object[] __args){
   var contract=active;
   var editView=activeEditViewShow;
   if(contract==null||editView==null||__args==null||__args.Length<1||__args[0]==null)return;
   try {
    if(!contract.IsEnabled())return;
    var setupData=__args[0];
    var existingInteractions=contract.OutpostInvParamsInteractions.GetValue(setupData);
    var existingTooltip=contract.OutpostInvParamsTooltip.GetValue(setupData);
    if(existingInteractions!=null&&existingTooltip!=null)return;
    object view, campaignController, campaignState, sourceChar;
    List<object> targets;
    if(!CanShowTransferUi(contract,editView,out view,out campaignController,out campaignState,out sourceChar,out targets))return;
    if(existingInteractions==null){
     var interactions=contract.EditViewInvInteractions.GetValue(editView);
     if(interactions!=null)contract.OutpostInvParamsInteractions.SetValue(setupData,interactions);
    }
    if(existingTooltip==null&&contract.EditViewInvTooltip!=null){
     var tooltipDelegate=Delegate.CreateDelegate(contract.OutpostInvParamsTooltip.FieldType,editView,contract.EditViewInvTooltip);
     contract.OutpostInvParamsTooltip.SetValue(setupData,tooltipDelegate);
    }
    __args[0]=setupData;
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character item transfer roster inventory hook disabled: "+error);
   }
  }

  public static void BeforeEquipmentContainerInit(ref object __6){
   var contract=active;
   var editView=activeEditViewShow;
   if(contract==null||editView==null||__6!=null)return;
   try {
    if(!contract.IsEnabled())return;
    object view, campaignController, campaignState, sourceChar;
    List<object> targets;
    if(!CanShowTransferUi(contract,editView,out view,out campaignController,out campaignState,out sourceChar,out targets))return;
    var interactions=contract.EditViewEquipInteractions.GetValue(editView);
    if(interactions!=null)__6=interactions;
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character item transfer roster equipment hook disabled: "+error);
   }
  }

  public static void BeforeShopViewShow(object __instance){
   var contract=active;
   if(contract==null||__instance==null)return;
   try {
    if(!contract.IsEnabled())return;
    BindInteractions(
     contract,
     __instance,
     contract.ShopViewInvInteractions.GetValue(__instance),
     contract.ShopViewEquipInteractions.GetValue(__instance)
    );
    if(borrowActive!=null)BindShopBorrowRightClick(contract,__instance,borrowActive.ShopViewShopInteractions);
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character item transfer shop UI disabled: "+error);
   }
  }

  public static void BeforeCraftViewShow(object __instance){
   var contract=active;
   if(contract==null||__instance==null)return;
   try {
    if(!contract.IsEnabled())return;
    BindInteractions(
     contract,
     __instance,
     contract.CraftViewInvInteractions.GetValue(__instance),
     null
    );
    if(borrowActive!=null)BindShopBorrowRightClick(contract,__instance,borrowActive.CraftViewShopInteractions);
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character item transfer crafting UI disabled: "+error);
   }
  }

  public static void AfterEquipmentContainerInit(object __instance){
   var contract=active;
   if(contract==null||__instance==null)return;
   try {
    if(!contract.IsEnabled())return;
    var interactions=contract.EquipContainerInteractions.GetValue(__instance);
    if(interactions==null||contract.EquipOnRightClick.GetValue(interactions)==null)return;
    var handler=Delegate.CreateDelegate(contract.EquipSlotOnRightClick.FieldType,__instance,contract.EquipContainerOnRightClick);
    BindEquipmentSlots(contract,contract.EquipContainerSlots.GetValue(__instance) as IEnumerable,handler);
    BindEquipmentSlots(contract,contract.EquipContainerSmallItems.GetValue(__instance) as IEnumerable,handler);
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character item transfer equipment slot hook disabled: "+error);
   }
  }

  static void BindEquipmentSlots(Contract contract,IEnumerable slots,Delegate handler){
   if(slots==null)return;
   foreach(var slot in slots){
    if(slot==null)continue;
    if(contract.EquipSlotDataGetter.Invoke(slot,null)==null)continue;
    if(contract.EquipSlotOnRightClick.GetValue(slot)==null)
     contract.EquipSlotOnRightClick.SetValue(slot,handler);
   }
  }

  public static void AfterTooltipParams(object __instance,object __0,object __result){
   var contract=active;
   if(contract==null||__instance==null||__0==null||__result==null)return;
   try {
    object view, campaignController, campaignState, sourceChar;
    List<object> targets;
    if(!CanShowTransferUi(contract,__instance,out view,out campaignController,out campaignState,out sourceChar,out targets))return;
    var itemId=contract.ItemDtoId.GetValue(__0);
    if(!CharacterOwnsItem(contract,sourceChar,itemId))return;

    var data=contract.TooltipParamsData.GetValue(__result);
    var hint=Activator.CreateInstance(contract.TooltipHintType);
    contract.TooltipHintText.SetValue(hint,contract.FormatHint(Text(contract,TextHint)));
    contract.TooltipHintIsAction.SetValue(hint,true);

    Array newHints;
    if(IsEditViewReadOnly(contract,__instance,sourceChar)){
     newHints=Array.CreateInstance(contract.TooltipHintType,1);
     newHints.SetValue(hint,0);
    } else {
     var oldHints=contract.TooltipDataHints.GetValue(data) as Array;
     int oldLen=oldHints==null?0:oldHints.Length;
     newHints=Array.CreateInstance(contract.TooltipHintType,oldLen+1);
     if(oldLen>0)Array.Copy(oldHints,newHints,oldLen);
     newHints.SetValue(hint,oldLen);
    }

    contract.TooltipDataHints.SetValue(data,newHints);
    contract.TooltipParamsData.SetValue(__result,data);
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character item transfer tooltip disabled: "+error);
   }
  }

  static void HandleInventoryRightClick(object viewState,object element){
   var contract=active;
   if(contract==null||viewState==null||element==null)return;
   try {
    if(contract.ItemElementIsEmptyGetter!=null&&(bool)contract.ItemElementIsEmptyGetter.Invoke(element,null))return;
    var itemDto=contract.ItemElementItemDataGetter.Invoke(element,null);
    var itemId=contract.ItemElementItemIdGetter.Invoke(element,null);
    OpenTransferModal(contract,viewState,itemId,itemDto);
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character item transfer click handler disabled: "+error);
   }
  }

  static void HandleEquipmentRightClick(object viewState,object itemDto){
   var contract=active;
   if(contract==null||viewState==null||itemDto==null)return;
   try {
    var itemId=contract.ItemDtoId.GetValue(itemDto);
    OpenTransferModal(contract,viewState,itemId,itemDto);
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character item transfer click handler disabled: "+error);
   }
  }

  static bool CharacterOwnsItem(Contract contract,object character,object itemId){
   if(character==null||itemId==null)return false;
   var tucked=(IList)contract.CharTuckedItemIds.GetValue(character);
   if(tucked!=null&&tucked.Contains(itemId))return true;
   var equipped=(IList)contract.CharEquippedItemIds.GetValue(character);
   return equipped!=null&&equipped.Contains(itemId);
  }

  static string FormatItemName(Contract contract,object itemDto,object itemDef){
   if(itemDto!=null&&contract.ItemDtoNameLocalized!=null){
    var localized=(string)contract.ItemDtoNameLocalized.GetValue(itemDto);
    if(!String.IsNullOrWhiteSpace(localized))return localized;
   }
   if(itemDef!=null){
    if(contract.ItemDefNameLocKey!=null){
     var translated=contract.TranslateKey((string)contract.ItemDefNameLocKey.GetValue(itemDef));
     if(!String.IsNullOrWhiteSpace(translated))return translated;
    }
    var raw=(string)contract.ItemDefName.GetValue(itemDef);
    if(!String.IsNullOrWhiteSpace(raw))return raw;
   }
   return String.Empty;
  }

  static string FormatTargetLabel(Contract contract,object targetChar,bool canReceive){
   string name=(string)contract.CharName.GetValue(targetChar)??String.Empty;
   string className=null;
   if(contract.CharClassDefGetter!=null){
    var classDef=contract.CharClassDefGetter.Invoke(targetChar,null);
    if(classDef!=null){
     if(contract.ClassDefClassName!=null)
      className=contract.TranslateKey((string)contract.ClassDefClassName.GetValue(classDef));
     if(String.IsNullOrWhiteSpace(className)&&contract.ClassDefName!=null)
      className=(string)contract.ClassDefName.GetValue(classDef);
    }
   }
   string label=String.IsNullOrWhiteSpace(className)||String.Equals(name,className,StringComparison.OrdinalIgnoreCase)
    ?name
    :name+" ("+className+")";
   int partyState=Convert.ToInt32(contract.CharPartyState.GetValue(targetChar));
   if(partyState==contract.PartyRemoved)
    label+=" ["+Text(contract,TextRoster)+"]";
   if(!canReceive)
    label+=" ("+Text(contract,TextAlreadyOwned)+")";
   return label;
  }

  static void OpenTransferModal(Contract contract,object viewState,object itemId,object itemDto){
   object view, campaignController, campaignState, sourceChar;
   List<object> targets;
   if(!CanShowTransferUi(contract,viewState,out view,out campaignController,out campaignState,out sourceChar,out targets))return;
   if(contract.ViewCurrentModalGetter!=null){
    var currentModal=contract.ViewCurrentModalGetter.Invoke(view,null);
    if(currentModal!=null&&contract.GenericListModalType.IsInstanceOfType(currentModal))return;
   }
   if(!CharacterOwnsItem(contract,sourceChar,itemId))return;

   var defRepo=contract.CampaignDefRepoGetter.Invoke(campaignController,null);
   var itemsDict=(IDictionary)contract.DefRepoItems.GetValue(defRepo);
   if(itemsDict==null||!itemsDict.Contains(itemId))return;
   var itemDef=itemsDict[itemId];

   var charController=contract.CampaignCharControllerGetter.Invoke(campaignController,null);
   var listType=typeof(List<>).MakeGenericType(contract.ListItemType);
   var modalItems=(IList)Activator.CreateInstance(listType);
   int firstEnabled=-1;
   for(int i=0;i<targets.Count;i++){
    var target=targets[i];
    bool canReceive=(bool)contract.CanHaveItem.Invoke(charController,new object[]{target,itemDef,false});
    if(canReceive&&firstEnabled<0)firstEnabled=i;
    var entry=contract.ListItemCtor.Invoke(null);
    contract.ListItemItem.SetValue(entry,contract.CharIdGetter.Invoke(target,null));
    contract.ListItemText.SetValue(entry,FormatTargetLabel(contract,target,canReceive));
    contract.ListItemEnabled.SetValue(entry,canReceive);
    modalItems.Add(entry);
   }

   bool isEquipped=((IList)contract.CharEquippedItemIds.GetValue(sourceChar)).Contains(itemId);
   string itemName=FormatItemName(contract,itemDto,itemDef);
   string sourceName=(string)contract.CharName.GetValue(sourceChar)??String.Empty;
   string body=String.Format(Text(contract,isEquipped?TextBodyEquipped:TextBody),itemName,sourceName);
   string confirmText=firstEnabled>=0?Text(contract,TextConfirm):null;
   string cancelText=Text(contract,firstEnabled>=0?TextCancel:TextClose);

   var sourceId=contract.CharIdGetter.Invoke(sourceChar,null);
   var choreographer=contract.StateChoreographerGetter.Invoke(viewState,null);
   var onResultType=typeof(Action<>).MakeGenericType(contract.ListItemType);
   var onResult=CreateSingleArgDelegate(onResultType,selected=>{
    if(selected==null||!contract.IsEnabled())return;
    if(!(bool)contract.ListItemEnabled.GetValue(selected))return;
    var targetId=contract.ListItemItem.GetValue(selected);
    if(targetId==null||Equals(sourceId,targetId))return;
    var currentCampaignState=contract.CampaignStateGetter.Invoke(campaignController,null);
    if(!IsInOutpost(contract,currentCampaignState))return;
    var currentSource=FindCharacter(contract,currentCampaignState,sourceId);
    var currentTarget=FindCharacter(contract,currentCampaignState,targetId);
    if(currentSource==null||currentTarget==null||!IsCreatedCharacter(contract,currentSource)||!IsCreatedCharacter(contract,currentTarget))return;
    if(!CanControlInView(contract,view,currentSource))return;
    if(!CharacterOwnsItem(contract,currentSource,itemId))return;
    if(!(bool)contract.CanHaveItem.Invoke(charController,new object[]{currentTarget,itemDef,false}))return;
    contract.ChoreographerExecuteCommand.Invoke(choreographer,new object[]{
     TransferItemCommand,
     new object[]{sourceId,targetId,itemId}
    });
    contract.PlayTransferSound();
   });

   var modal=contract.GenericListModalCtor.Invoke(new object[]{
    Text(contract,TextTitle),
    body,
    modalItems,
    firstEnabled,
    confirmText,
    cancelText,
    onResult,
    true,
    1
   });
   contract.ViewPushState.Invoke(view,new object[]{modal,true});
  }
 }
}
