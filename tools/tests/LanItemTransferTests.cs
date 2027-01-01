using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using FrosthavenLan;
using HarmonyLib;
using FHRL;
using FHGUI;
using FHGUI.Common.Tooltips;
using FHGUI.DTO;
using FHGUI.Elements;
using FHGUI.Modules;
using FHGUI.States;

namespace FHRL {
 public sealed class FHGameException:Exception {
  public FHGameException(string message):base(message){}
 }
 public sealed class FHMultiplayerException:Exception {
  public FHMultiplayerException(string message):base(message){}
 }
 public sealed class CharacterID {
  public Guid ID;
  public CharacterID(Guid id){ID=id;}
  public bool IsValid { get { return ID!=Guid.Empty; } }
  public override bool Equals(object obj){
   var other=obj as CharacterID;
   return other!=null&&ID==other.ID;
  }
  public override int GetHashCode(){return ID.GetHashCode();}
 }
 public struct ItemID {
  public uint ID;
  public ItemID(uint id){ID=id;}
  public override bool Equals(object obj){return obj is ItemID&&((ItemID)obj).ID==ID;}
  public override int GetHashCode(){return ID.GetHashCode();}
 }
 public struct PlayerID {
  public int ID;
  public PlayerID(int id){ID=id;}
  public override bool Equals(object obj){return obj is PlayerID&&((PlayerID)obj).ID==ID;}
  public override int GetHashCode(){return ID.GetHashCode();}
 }
 public struct PartySlotID {
  public uint ID;
  public PartySlotID(uint id){ID=id;}
  public bool IsValid { get { return ID>0; } }
 }
 public enum OutpostPhase {
  Invalid=0,
  TimePassage=1,
  Event=2,
  Downtime=3
 }
 public enum CharacterPartyStateType {
  InParty=0,
  Removed=1,
  Retired=2,
  CreationProcess=3,
  RetireProcess=4
 }
 public enum ItemEquipType {
  SmallItem=0,
  Head=1,
  Body=2,
  Feet=3,
  OneHandWeapon=4,
  TwoHandWeapon=5
 }
 public sealed class CharacterClassDef {
  public string Name;
  public string ClassName;
 }
 public sealed class ItemDef {
  public ItemID ID;
  public string Name;
  public string NameLocKey;
  public ItemEquipType Type;
  public uint Quantity=2;
  public bool CanBePurchased { get; set; }
  public bool CanBeCrafted { get; set; }
  public bool CanBeBrewed { get; set; }
 }
 public sealed class DefRepository {
  public Dictionary<ItemID,ItemDef> Items=new Dictionary<ItemID,ItemDef>();
 }
 public struct OutpostResources {
  public int Lumber, Metal, Hide, Arrowvine, Axenut, Corpsecap, Flamefruit, Rockroot, Snowthistle;
  public void Add(OutpostResources delta){
   Lumber+=delta.Lumber; Metal+=delta.Metal; Hide+=delta.Hide;
   Arrowvine+=delta.Arrowvine; Axenut+=delta.Axenut; Corpsecap+=delta.Corpsecap;
   Flamefruit+=delta.Flamefruit; Rockroot+=delta.Rockroot; Snowthistle+=delta.Snowthistle;
  }
 }
 public sealed class OutpostController {
  public OutpostState State;
  public void Action_AddResources(OutpostResources delta){State.Resources.Add(delta);}
 }
 public sealed class OutpostState {
  public OutpostResources Resources;
  public OutpostPhase Phase { get; set; }
 }
 public sealed class ClassCardDef { public int ClassID; public string Name="Strike",NameLocKey=""; }
 public struct ClassCardID { public uint ID; }
 public struct CardEnhancementTypeID { public string ID; }
 public sealed class EnhacementSlot {
  public int Effect;
  public uint SlotIndex;
  public string AbilityName;
 }
 public sealed class CardEnhancementSlotState {
  public int AbilityIndex {get;set;}
  public int SlotIndex {get;set;}
  public EnhacementSlot SlotDef {get;set;}
  public CardEnhancementTypeID EnhancementID {get;set;}
 }
 public sealed class ClassCardState {
  public ClassCardDef CardDef {get;set;}
  public ClassCardID CardID {get;set;}
  public readonly List<CardEnhancementSlotState> EnhancedSlots=new List<CardEnhancementSlotState>();
  public ClassCardState(uint id,int cls,string name="Strike"){
   CardID=new ClassCardID{ID=id};
   CardDef=new ClassCardDef{ClassID=cls,Name=name};
  }
 }
 public sealed class Enhancer {
  public bool Enabled {get;set;}
  public List<ClassCardState> Shared;
  public List<ClassCardState> GetCardModifications(CharacterState hero){return Shared??hero.CardModifications;}
 }
 public sealed class CharacterState {
  public int ClassID {get;set;}
  public List<ClassCardState> CardModifications=new List<ClassCardState>();
  public uint Gold;
  public OutpostResources Resources;
  CharacterID _id;
  CharacterClassDef _classDef;
  public DefRepository Repo;
  public CharacterID ID { get { return _id; } }
  public CharacterClassDef ClassDef { get { return _classDef; } }
  public string Name;
  public CharacterPartyStateType PartyState;
  public List<ItemID> EquipedItemIDs=new List<ItemID>();
  public List<ItemID> TuckedItemIDs=new List<ItemID>();
  public CharacterState(Guid id,string name,CharacterPartyStateType state,CharacterClassDef classDef,DefRepository repo){
   _id=new CharacterID(id);
   Name=name;
   PartyState=state;
   _classDef=classDef;
   Repo=repo;
  }
  public IEnumerable<ItemDef> EquipedItems {
   get { return EquipedItemIDs.Where(id=>Repo.Items.ContainsKey(id)).Select(id=>Repo.Items[id]); }
  }
 }
 public sealed class CampaignState {
  public enum PartyTravelStateType {
   Invalid=0,
   WaitingInOutpost=1,
   Travelling=2,
   InScenario=3
  }
  public OutpostState Outpost=new OutpostState{Phase=OutpostPhase.Downtime};
  public List<CharacterState> AllCharacters=new List<CharacterState>();
  public PartyTravelStateType PartyTravelState { get; set; }
  public bool UnresolvedAttack;
  public CampaignState(){PartyTravelState=PartyTravelStateType.WaitingInOutpost;}
  public IEnumerable<CharacterState> ActiveCharacters {
   get { return AllCharacters.Where(c=>c.PartyState==CharacterPartyStateType.InParty||c.PartyState==CharacterPartyStateType.Removed); }
  }
  public bool HasUnresolvedAttack(){return UnresolvedAttack;}
 }
 public abstract class CampaignEvent {
  public sealed class CharacterLoseItem:CampaignEvent {
   public CharacterState Character;
   public ItemDef Item;
   public string Source;
  }
  public sealed class CharacterGainItem:CampaignEvent {
   public CharacterState Character;
   public ItemDef Item;
   public string Source;
  }
  public sealed class CharacterUnequipItem:CampaignEvent {
   public CharacterState Character;
   public ItemDef Item;
  }
 }
 public sealed class CampaignController {
  public Enhancer EnhancementController {get;set;}
  public OutpostController OutpostController { get { return new OutpostController{State=State.Outpost}; } }
  public sealed class Result {
   public readonly List<CampaignEvent> Events=new List<CampaignEvent>();
  }
  Result currentResult;
  public CampaignState State { get; set; }
  public DefRepository DefRepository { get; set; }
  public CharacterController CharacterController { get; set; }
  public void BeginResult(){currentResult=new Result();}
  public void Notify(CampaignEvent evt){if(currentResult!=null)currentResult.Events.Add(evt);}
  public Result EndResult(){var r=currentResult;currentResult=null;return r;}
 }
 public sealed class CharacterController {
  public void Action_AddGold(CharacterState character,int amount){character.Gold+=(uint)amount;}
  public void Action_AddResources(CharacterState character,OutpostResources delta){character.Resources.Add(delta);}
  public CampaignController Campaign;
  public readonly List<CharacterState> UpdatedPersonalQuests=new List<CharacterState>();
  public readonly List<CharacterState> SmallItemLimitChecks=new List<CharacterState>();
  public readonly Dictionary<CharacterState,uint> MaxOneHandOverride=new Dictionary<CharacterState,uint>();
  public bool CanHaveItem(CharacterState character,ItemDef item,bool throwException){
   bool alreadyHas=character.EquipedItemIDs.Contains(item.ID)||character.TuckedItemIDs.Contains(item.ID);
   if(alreadyHas){
    if(throwException)throw new FHGameException("Character already owns item "+item.Name);
    return false;
   }
   return true;
  }
  public void Action_UpdatePersonalQuest(CharacterState character){UpdatedPersonalQuests.Add(character);}
  public void Action_EnsureSmallItemLimit(CharacterState character){SmallItemLimitChecks.Add(character);}
  public uint GetMaxOneHandSlots(CharacterState character){
   uint value;
   return MaxOneHandOverride.TryGetValue(character,out value)?value:1u;
  }
  public void Action_UnequipItem(CharacterState character,ItemDef item){
   character.EquipedItemIDs.Remove(item.ID);
   character.TuckedItemIDs.Add(item.ID);
   if(Campaign!=null)Campaign.Notify(new CampaignEvent.CharacterUnequipItem{Character=character,Item=item});
  }
 }
 public sealed class MultiplayerGameState {
  public sealed class Player {
   public PlayerID ID;
  }
  public List<Player> Players=new List<Player>();
  public PlayerID? PartyLeaderID;
 }
 public sealed class MultiplayerCommand {
  public string Name;
  public PlayerID PlayerID { get; set; }
  public object[] Parameters;
  public object GetData(DefRepository repo,Type type,int index){
   if(Parameters==null||index<0||index>=Parameters.Length)return null;
   return Parameters[index];
  }
 }
 public sealed class MultiplayerGameController {
  public sealed class Result {
   public CampaignController.Result CampaignResult;
   public PlayerID PlayerID;
   public Result(CampaignController.Result campaignResult,PlayerID playerId){
    CampaignResult=campaignResult;
    PlayerID=playerId;
   }
  }
  public CampaignController CampaignController { get; set; }
  public MultiplayerGameState GameState { get; set; }
  public DefRepository DefRepository { get; set; }
  public readonly Dictionary<CharacterID,PartySlotID> Slots=new Dictionary<CharacterID,PartySlotID>();
  public readonly List<string> ExecutedStockCommands=new List<string>();
  public readonly List<string> PostProcessedCommands=new List<string>();
  public void IsValidPlayer(PlayerID playerId){
   if(!GameState.Players.Any(p=>p.ID.Equals(playerId)))
    throw new FHMultiplayerException("Unknown player "+playerId.ID);
  }
  public PartySlotID GetSlotForCharacter(CharacterState character){
   PartySlotID slot;
   return Slots.TryGetValue(character.ID,out slot)?slot:new PartySlotID(0);
  }
  public void PostProcessCampaignCommand(CampaignController.Result result,MultiplayerCommand cmd){
   PostProcessedCommands.Add(cmd.Name);
  }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public Result ExecuteCommand(MultiplayerCommand cmd){
   ExecutedStockCommands.Add(cmd.Name);
   return new Result(new CampaignController.Result(),cmd.PlayerID);
  }
 }
}

public static class FHMultiplayerUtils {
 public static readonly Dictionary<CharacterID,PlayerID> CharacterOwners=new Dictionary<CharacterID,PlayerID>();
 public static readonly Dictionary<CharacterState,PlayerID> ClientCharacterRefs=new Dictionary<CharacterState,PlayerID>();
 public static readonly Dictionary<PartySlotID,MultiplayerGameState.Player> SlotOwners=new Dictionary<PartySlotID,MultiplayerGameState.Player>();
 public static bool PlayerOwnsCharacter(MultiplayerGameController controller,PlayerID playerId,CharacterState character){
  PlayerID owner;
  return character!=null&&ClientCharacterRefs.TryGetValue(character,out owner)&&owner.Equals(playerId);
 }
 public static bool PlayerOwnsCharacter(MultiplayerGameController controller,PlayerID playerId,CharacterID characterId){
  PlayerID owner;
  return characterId!=null&&characterId.IsValid&&CharacterOwners.TryGetValue(characterId,out owner)&&owner.Equals(playerId);
 }
 public static MultiplayerGameState.Player GetSlotOwner(MultiplayerGameController controller,PartySlotID slotId){
  MultiplayerGameState.Player owner;
  return SlotOwners.TryGetValue(slotId,out owner)?owner:null;
 }
}

public sealed class FHMapChoreographer {
 public static FHMapChoreographer Instance { get; set; }
 public FHGUI.FHMapView View;
 public MultiplayerGameController Controller;
 public PlayerID CurrentPlayerId;
 public readonly List<string> SubmittedCommands=new List<string>();
 public object ExecuteCommand(string name,object[] parameters){
  SubmittedCommands.Add(name);
  return Controller.ExecuteCommand(new MultiplayerCommand{
   Name=name,
   PlayerID=CurrentPlayerId,
   Parameters=parameters
  });
 }
}

namespace GLOOM {
 public static class LocalizationManager {
  public static readonly Dictionary<string,string> Translations=new Dictionary<string,string>();
  public static string GetTranslation(string term,bool fixForRTL=true,int maxLineLengthForRTL=0,bool ignoreRTLnumbers=true,bool applyParameters=false,object localParametersRoot=null,string overrideLanguage=null,bool skipWarnings=false,bool useDefaultIfMissing=false,bool returnNullIfNotFound=false){
   string val;
   if(Translations.TryGetValue(term,out val))return val;
   return returnNullIfNotFound?null:term;
  }
 }
}

namespace I2.Loc {
 public static class LocalizationManager {
  public static string CurrentLanguageCode { get; set; }
 }
}

public sealed class UIInfoTools {
 public static UIInfoTools Instance { get; set; }
 public string itemUnequipAudioItem="UI_Item_Unequip";
}

public static class AudioControllerUtils {
 public static readonly List<string> PlayedSounds=new List<string>();
 public static void PlaySound(string audioItem,bool oneShot){PlayedSounds.Add(audioItem);}
}

namespace FHGUI {
 public sealed class FHInputEventElement {
  public enum UserInteractionType {
   Click=0,
   RightClick=1,
   DoubleClick=2
  }
 }
 public static class FHUILocFormatting {
  public static string GetActionIconFormat(FHInputEventElement.UserInteractionType interaction){
   return interaction==FHInputEventElement.UserInteractionType.RightClick?"<sprite name=RightKey>":"";
  }
 }
 public class FHMapViewState {
  public FHMapView View { get; set; }
  public FHMapChoreographer Choreographer { get; set; }
 }
 public sealed class FHMapView {
  public FHGUI.Modules.ModulesCatalogue Modules=new FHGUI.Modules.ModulesCatalogue();
  public FHMapViewState CurrentState { get; set; }
  public CampaignController GameController { get; set; }
  public MultiplayerGameController MultiplayerGameController { get; set; }
  public CharacterState SelectedCharacter { get; set; }
  public bool IsSoloGame { get; set; }
  public bool IsPartyLeader { get; set; }
  public PlayerID PlayerID { get; set; }
  public FHMapViewState CurrentModalState { get; set; }
  public readonly List<FHMapViewState> PushedModals=new List<FHMapViewState>();
  public readonly List<bool> PushedAvoidDuplicates=new List<bool>();
  public void PushState(FHMapViewState state,bool avoidDuplicates){
   PushedModals.Add(state);
   PushedAvoidDuplicates.Add(avoidDuplicates);
   CurrentModalState=state;
  }
 }
}

namespace FHGUI.DTO {
 public sealed class ItemCraftCostDTO {}
 public sealed class ResourceCostDTO {
  public ItemCraftCostDTO Source;
  public ResourceCostDTO(ItemCraftCostDTO craftCost){Source=craftCost;}
 }
 public sealed class ItemDataDTO {
  public ItemID ID;
  public string NameLocalized;
  public uint Quantity=1;
  public int MaxQuantity=2;
  public bool ShowCost;
  public bool CanBuy=true;
  public bool OwnedInstance;
  public ItemCraftCostDTO CraftCost;
  public ResourceCostDTO ResourceCost;
  public ItemDataDTO(){}
  public ItemDataDTO(ItemDef def,uint? overrideCost){
   ID=def.ID;
   NameLocalized=def.Name;
   Quantity=def.Quantity;
   MaxQuantity=(int)def.Quantity;
  }
  public static List<ItemDataDTO> FromItemDefStacked(IEnumerable<ItemDef> items,CharacterState characterState,bool showCost,bool showEquipped,Func<ItemDef,uint> overrideCost){
   var list=new List<ItemDataDTO>();
   foreach(var def in items){
    var dto=new ItemDataDTO(def,overrideCost==null?(uint?)null:overrideCost(def));
    dto.ShowCost=showCost;
    list.Add(dto);
   }
   return list;
  }
 }
 public sealed class BrewableRecipeDTO {
  public ItemID ID;
  public ItemDataDTO Potion;
  public int RemainingCrafts;
  public bool Hidden;
 }
 public sealed class CharacterDataDTO {
  public CharacterID CharacterID;
  public string Name;
 }
 public sealed class CardDTO {
  public int Id;
  public string NameLocKey;
 }
 public sealed class CardEnhancementSlotDTO {
  public int Effect;
  public uint SlotIndex;
  public string AbilityName;
  public bool InUse;
 }
 public sealed class CardEnhancementDTO {
  public string ID;
  public string NameLocalized;
  public bool Sloted;
 }
}

namespace FHGUI.Common.Tooltips {
 public sealed class FHItemTooltip {
  public delegate ItemTooltipParams ItemTooltipParamsFunc(ItemDataDTO item);
  public struct ItemTooltipHint {
   public string Text;
   public bool IsAction;
  }
  public struct ItemTooltipData {
   public ItemTooltipHint[] Hints;
  }
  public sealed class ItemTooltipParams {
   public ItemTooltipData Data;
  }
 }
}

namespace FHGUI.Modules {
 public sealed class UIOutpostItemElement {
  public ItemID ItemID { get; set; }
  public ItemDataDTO ItemData { get; set; }
  public bool IsEmpty { get; set; }
 }
 public sealed class UIItemElementInteractionEvents {
  public delegate void OnUIEvent(UIOutpostItemElement element);
  public OnUIEvent OnRightClick;
 }
 public sealed class UIItemInteractionEvents {
  public delegate void OnUIEvent(ItemDataDTO item);
  public OnUIEvent OnRightClick;
 }
 public sealed class UIAlchemistItemElementInteractionEvents {
  public delegate void OnUIEvent(UIAlchemistInventoryElement.Params slot);
  public OnUIEvent OnRightClick;
 }
 public sealed class UIAlchemistInventoryElement {
  public struct Params {
   public BrewableRecipeDTO RecipeDto;
   public UIAlchemistItemElementInteractionEvents ElementInteractions;
  }
  public FHGUI.Elements.FakeEnhancementButton m_Button=new FHGUI.Elements.FakeEnhancementButton();
  public Params Data { get; set; }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public void Init(Params slotParams){Data=slotParams;}
 }
 public sealed class ModulesCatalogue {
  public FHGUI.Elements.ToastNotificationsContainer ToastNotifications=new FHGUI.Elements.ToastNotificationsContainer();
 }
 public sealed class UIOutpostEquipmentItemElement {
  public ItemDataDTO Data { get; set; }
  public Action<UIOutpostEquipmentItemElement> _onRightClick;
  public void TriggerRightClick(){
   if(_onRightClick!=null)_onRightClick(this);
  }
 }
 public sealed class OutpostInventoryViewModule {
  public struct Params {
   public IEnumerable<ItemDataDTO> Items;
   public FHItemTooltip.ItemTooltipParamsFunc TooltipParams;
   public UIItemElementInteractionEvents ElementInteractionEvents;
  }
  public Params LastParams;
  [MethodImpl(MethodImplOptions.NoInlining)]
  public void Init(Params setupData){
   LastParams=setupData;
  }
 }
}

namespace FHGUI.Elements {
 public sealed class UIEquipmentContainerElement {
  public List<UIOutpostEquipmentItemElement> _equipmentSlots=new List<UIOutpostEquipmentItemElement>();
  public List<UIOutpostEquipmentItemElement> _smallItems=new List<UIOutpostEquipmentItemElement>();
  public UIItemInteractionEvents _interactionEvents;
  [MethodImpl(MethodImplOptions.NoInlining)]
  public void Init(IEnumerable<ItemDataDTO> items,uint level,uint unlockedSmall,uint maxSmall,uint maxOneHand,object tooltipFunc,UIItemInteractionEvents interactions){
   _interactionEvents=interactions;
   // Mirror real Frosthaven bug: stock Init leaves _onRightClick null on slots
   foreach(var s in _equipmentSlots)s._onRightClick=null;
   foreach(var s in _smallItems)s._onRightClick=null;
  }
  public void OnRightClick(UIOutpostEquipmentItemElement slot){
   if(slot==null||slot.Data==null)return;
   if(_interactionEvents!=null&&_interactionEvents.OnRightClick!=null)
    _interactionEvents.OnRightClick(slot.Data);
  }
 }
 public sealed class ToastNotificationsContainer {
  public readonly List<string> Messages=new List<string>();
  public void ShowNotification(string notificationText){Messages.Add(notificationText);}
 }
 public sealed class FakeClickEvent {
  public readonly List<Action> Listeners=new List<Action>();
  public void AddListener(Action listener){Listeners.Add(listener);}
  public void Invoke(){foreach(var l in Listeners.ToArray())l();}
 }
 public sealed class FakeEnhancementButton {
  public FakeClickEvent onClick { get; private set; }
  public FakeClickEvent onRightClick { get; private set; }
  public FakeEnhancementButton(){onClick=new FakeClickEvent();onRightClick=new FakeClickEvent();}
 }
 public sealed class UICardEnhancementElement {
  public struct Params {
   public CardDTO card;
   public CardEnhancementDTO enhancement;
   public CardEnhancementSlotDTO slot;
  }
  public FakeEnhancementButton m_Button=new FakeEnhancementButton();
  public Params Data { get; set; }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public void InitCache(){GC.KeepAlive(this);}
 }
}

namespace FHGUI.States {
 public class EnhancerViewState:FHMapViewState {}
 public sealed class GenericModalViewState:FHMapViewState {
  public string Text;
  public string Title;
  public string ConfirmButton;
  public string CancelButton;
  public Action<bool> OnResult;
  public bool CanCancel;
  public bool IsSyncPoint;
  public GenericModalViewState(string text,string title,string confirmButton,string cancelButton,Action<bool> onResult,bool canCancel,bool isSyncPoint){
   Text=text;
   Title=title;
   ConfirmButton=confirmButton;
   CancelButton=cancelButton;
   OnResult=onResult;
   CanCancel=canCancel;
   IsSyncPoint=isSyncPoint;
  }
 }
 public sealed class GenericListModalViewState:FHMapViewState {
  public sealed class ListItem {
   public object Item;
   public string Text;
   public bool Enabled;
  }
  public string Title;
  public string Text;
  public List<ListItem> Items;
  public int SelectedIndex;
  public string ConfirmButton;
  public string CancelButton;
  public Action<ListItem> OnResult;
  public bool BackgroundEnabled;
  public int Columns;
  public GenericListModalViewState(string title,string text,IEnumerable<ListItem> items,int selectedIndex,string confirmButton,string cancelButton,Action<ListItem> onResult,bool backgroundEnabled,int columns){
   Title=title;
   Text=text;
   Items=items.ToList();
   SelectedIndex=selectedIndex;
   ConfirmButton=confirmButton;
   CancelButton=cancelButton;
   OnResult=onResult;
   BackgroundEnabled=backgroundEnabled;
   Columns=columns;
  }
 }
 public sealed class CharacterEquipmentViewState:FHMapViewState {
  public UIItemElementInteractionEvents _inventoryElementInteractions=new UIItemElementInteractionEvents();
  public UIItemInteractionEvents _equipmentElementInteractions=new UIItemInteractionEvents();
  public int ShowCount;
  [MethodImpl(MethodImplOptions.NoInlining)]
  public void OnShow(){ShowCount++;}
  [MethodImpl(MethodImplOptions.NoInlining)]
  public FHItemTooltip.ItemTooltipParams InventoryTooltipParams(ItemDataDTO item){
   return new FHItemTooltip.ItemTooltipParams{
    Data=new FHItemTooltip.ItemTooltipData{
     Hints=new[]{new FHItemTooltip.ItemTooltipHint{Text="Equip",IsAction=true}}
    }
   };
  }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public FHItemTooltip.ItemTooltipParams EquipmentTooltipParams(ItemDataDTO item){
   return new FHItemTooltip.ItemTooltipParams{
    Data=new FHItemTooltip.ItemTooltipData{Hints=new FHItemTooltip.ItemTooltipHint[0]}
   };
  }
 }
 public sealed class ShopViewState:FHMapViewState {
  public UIItemElementInteractionEvents _shopElementInteractions=new UIItemElementInteractionEvents();
  public UIItemElementInteractionEvents _heroInventoryElementInteractions=new UIItemElementInteractionEvents();
  public UIItemInteractionEvents _equipmentElementInteractions=new UIItemInteractionEvents();
  public int ShowCount;
  [MethodImpl(MethodImplOptions.NoInlining)]
  public void OnShow(){ShowCount++;}
  [MethodImpl(MethodImplOptions.NoInlining)]
  public FHItemTooltip.ItemTooltipParams ShopTooltipParams(ItemDataDTO item){
   return new FHItemTooltip.ItemTooltipParams{
    Data=new FHItemTooltip.ItemTooltipData{
     Hints=new[]{new FHItemTooltip.ItemTooltipHint{Text="Buy",IsAction=true}}
    }
   };
  }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public FHItemTooltip.ItemTooltipParams GetInventoryTooltipParams(ItemDataDTO item){
   return new FHItemTooltip.ItemTooltipParams{
    Data=new FHItemTooltip.ItemTooltipData{
     Hints=new[]{new FHItemTooltip.ItemTooltipHint{Text="Sell",IsAction=true}}
    }
   };
  }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public FHItemTooltip.ItemTooltipParams EquipmentTooltipData(ItemDataDTO item){
   return new FHItemTooltip.ItemTooltipParams{
    Data=new FHItemTooltip.ItemTooltipData{Hints=null}
   };
  }
 }
 public sealed class EditCharacterViewState:FHMapViewState {
  public UIItemElementInteractionEvents _heroInventoryElementInteractions=new UIItemElementInteractionEvents();
  public UIItemInteractionEvents _equipmentElementInteractions=new UIItemInteractionEvents();
  public OutpostInventoryViewModule EquipmentInventoryView=new OutpostInventoryViewModule();
  public FHGUI.Elements.UIEquipmentContainerElement EquipmentContainer=new FHGUI.Elements.UIEquipmentContainerElement();
  public CharacterDataDTO _overrideCharacterDTO;
  public bool _readOnly;
  public bool _dontRefresh;
  public int ShowCount;
  [MethodImpl(MethodImplOptions.NoInlining)]
  public void OnShow(){
   ShowCount++;
   bool canEdit=!_readOnly;
   EquipmentInventoryView.Init(new OutpostInventoryViewModule.Params{
    TooltipParams=canEdit?new FHItemTooltip.ItemTooltipParamsFunc(InventoryTooltipParams):null,
    ElementInteractionEvents=canEdit?_heroInventoryElementInteractions:null
   });
   EquipmentContainer.Init(
    null,3,2,3,2,
    new FHItemTooltip.ItemTooltipParamsFunc(EquipmentTooltipParams),
    canEdit?_equipmentElementInteractions:null
   );
  }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public FHItemTooltip.ItemTooltipParams InventoryTooltipParams(ItemDataDTO item){
   return new FHItemTooltip.ItemTooltipParams{
    Data=new FHItemTooltip.ItemTooltipData{
     Hints=new[]{new FHItemTooltip.ItemTooltipHint{Text="Equip",IsAction=true}}
    }
   };
  }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public FHItemTooltip.ItemTooltipParams EquipmentTooltipParams(ItemDataDTO item){
   return new FHItemTooltip.ItemTooltipParams{
    Data=new FHItemTooltip.ItemTooltipData{
     Hints=new[]{new FHItemTooltip.ItemTooltipHint{Text="Unequip",IsAction=true}}
    }
   };
  }
 }
 public sealed class CraftingViewState:FHMapViewState {
  public UIItemElementInteractionEvents _shopElementInteractions=new UIItemElementInteractionEvents();
  public UIItemElementInteractionEvents _heroInventoryElementInteractions=new UIItemElementInteractionEvents();
  public int ShowCount;
  [MethodImpl(MethodImplOptions.NoInlining)]
  public void OnShow(){ShowCount++;}
  [MethodImpl(MethodImplOptions.NoInlining)]
  public FHItemTooltip.ItemTooltipParams ShopTooltipParams(ItemDataDTO item){
   return new FHItemTooltip.ItemTooltipParams{
    Data=new FHItemTooltip.ItemTooltipData{
     Hints=new[]{new FHItemTooltip.ItemTooltipHint{Text="Craft",IsAction=true}}
    }
   };
  }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public FHItemTooltip.ItemTooltipParams InventoryTooltipParams(ItemDataDTO item){
   return new FHItemTooltip.ItemTooltipParams{
    Data=new FHItemTooltip.ItemTooltipData{
     Hints=new[]{new FHItemTooltip.ItemTooltipHint{Text="Equip",IsAction=true}}
    }
   };
  }
 }
 public sealed class AlchemistViewState:FHMapViewState {
  public UIAlchemistItemElementInteractionEvents _alchemistInventoryElementInteractions=new UIAlchemistItemElementInteractionEvents();
  public int ShowCount;
  [MethodImpl(MethodImplOptions.NoInlining)]
  public void OnShow(){ShowCount++;}
  [MethodImpl(MethodImplOptions.NoInlining)]
  public FHItemTooltip.ItemTooltipHint[] RecipeTooltipHints(BrewableRecipeDTO item){
   return new[]{new FHItemTooltip.ItemTooltipHint{Text="Brew",IsAction=true}};
  }
 }
}

namespace FHGUI.Services {
 public class FHMapViewService {
  public FHMapView _view;
 }
 public sealed class ItemViewService:FHMapViewService {
  public bool IsTravellingMerchant { get; set; }
  public List<ItemDataDTO> StockItems=new List<ItemDataDTO>();
  public uint OverrideGoldCost(ItemDef item,CharacterState character){return 20;}
  [MethodImpl(MethodImplOptions.NoInlining)]
  public IEnumerable<ItemDataDTO> GetPurchasableItems(CharacterState character,bool stacked){
   return new List<ItemDataDTO>(StockItems);
  }
 }
 public sealed class CraftingViewService:FHMapViewService {
  public List<ItemDataDTO> StockItems=new List<ItemDataDTO>();
  public ItemDataDTO FillItemCraftCost(ItemDef itemDef,CharacterState character){
   var dto=new ItemDataDTO(itemDef,null);
   dto.CraftCost=new ItemCraftCostDTO();
   return dto;
  }
  [MethodImpl(MethodImplOptions.NoInlining)]
  public List<ItemDataDTO> GetCraftableItems(CharacterState character,bool stacked){
   return new List<ItemDataDTO>(StockItems);
  }
 }
}

class LanItemTransferTests {
 static void Require(bool condition,string label){
  if(!condition)throw new Exception("FAIL: "+label);
  Console.WriteLine("PASS: "+label);
 }

 static void ExpectThrows<TException>(Action action,string label) where TException:Exception {
  try {
   action();
  } catch(TException){
   Console.WriteLine("PASS: "+label);
   return;
  } catch(Exception other){
   throw new Exception("FAIL: "+label+" (expected "+typeof(TException).Name+", got "+other.GetType().Name+": "+other.Message+")");
  }
  throw new Exception("FAIL: "+label+" (did not throw "+typeof(TException).Name+")");
 }

 sealed class Fixture {
  public readonly DefRepository Repo=new DefRepository();
  public readonly CampaignState CampaignState=new CampaignState();
  public readonly CampaignController Campaign=new CampaignController();
  public readonly CharacterController CharController=new CharacterController();
  public readonly MultiplayerGameState MpState=new MultiplayerGameState();
  public readonly MultiplayerGameController MpController=new MultiplayerGameController();
  public readonly FHMapChoreographer Choreographer=new FHMapChoreographer();
  public readonly FHMapView View=new FHMapView();
  public readonly CharacterEquipmentViewState EquipView=new CharacterEquipmentViewState();
  public readonly EditCharacterViewState EditView=new EditCharacterViewState();
  public readonly ShopViewState ShopView=new ShopViewState();
  public readonly CraftingViewState CraftView=new CraftingViewState();
  public readonly AlchemistViewState AlchemistView=new AlchemistViewState();
  public readonly FHGUI.Services.ItemViewService ItemService=new FHGUI.Services.ItemViewService();
  public readonly FHGUI.Services.CraftingViewService CraftService=new FHGUI.Services.CraftingViewService();

  public readonly ItemDef Boots, Sword, Shield, Dagger, Potion;
  public readonly CharacterState BannerSpear, Blinkblade, RosterDrifter, RetiredDeathwalker, CreatingGeminate;
  public readonly PlayerID HostId=new PlayerID(1);
  public readonly PlayerID GuestId=new PlayerID(2);

  public Fixture(){
   Boots=new ItemDef{ID=new ItemID(1),Name="Boots of Speed",NameLocKey="ITEM_BOOTS",Type=ItemEquipType.Feet,Quantity=2,CanBePurchased=true};
   Sword=new ItemDef{ID=new ItemID(2),Name="Crude Spear",NameLocKey="ITEM_SPEAR",Type=ItemEquipType.OneHandWeapon,Quantity=2,CanBeCrafted=true};
   Shield=new ItemDef{ID=new ItemID(3),Name="Heater Shield",NameLocKey="ITEM_SHIELD",Type=ItemEquipType.OneHandWeapon,Quantity=2,CanBePurchased=true};
   Dagger=new ItemDef{ID=new ItemID(4),Name="Iron Dagger",NameLocKey="ITEM_DAGGER",Type=ItemEquipType.OneHandWeapon,Quantity=1,CanBeCrafted=true};
   Potion=new ItemDef{ID=new ItemID(5),Name="Healing Potion",NameLocKey="ITEM_POTION",Type=ItemEquipType.SmallItem,Quantity=2,CanBeBrewed=true};
   foreach(var item in new[]{Boots,Sword,Shield,Dagger,Potion})Repo.Items[item.ID]=item;

   var spearClass=new CharacterClassDef{Name="BannerSpear",ClassName="CLASS_SPEAR"};
   var blinkClass=new CharacterClassDef{Name="Blinkblade",ClassName="CLASS_BLINK"};
   var drifterClass=new CharacterClassDef{Name="Drifter",ClassName="CLASS_DRIFTER"};
   var deathClass=new CharacterClassDef{Name="Deathwalker",ClassName="CLASS_DEATH"};
   var gemClass=new CharacterClassDef{Name="Geminate",ClassName="CLASS_GEM"};

   BannerSpear=new CharacterState(Guid.NewGuid(),"Ayla",CharacterPartyStateType.InParty,spearClass,Repo);
   Blinkblade=new CharacterState(Guid.NewGuid(),"Bram",CharacterPartyStateType.InParty,blinkClass,Repo);
   RosterDrifter=new CharacterState(Guid.NewGuid(),"Cora",CharacterPartyStateType.Removed,drifterClass,Repo);
   RetiredDeathwalker=new CharacterState(Guid.NewGuid(),"Dax",CharacterPartyStateType.Retired,deathClass,Repo);
   CreatingGeminate=new CharacterState(Guid.NewGuid(),"Eli",CharacterPartyStateType.CreationProcess,gemClass,Repo);

   CampaignState.AllCharacters.AddRange(new[]{BannerSpear,Blinkblade,RosterDrifter,RetiredDeathwalker,CreatingGeminate});
   Campaign.State=CampaignState;
   Campaign.DefRepository=Repo;
   Campaign.CharacterController=CharController;
   CharController.Campaign=Campaign;

   MpState.Players.Add(new MultiplayerGameState.Player{ID=HostId});
   MpState.PartyLeaderID=HostId;
   MpController.CampaignController=Campaign;
   MpController.GameState=MpState;
   MpController.DefRepository=Repo;
   MpController.Slots[BannerSpear.ID]=new PartySlotID(1);
   MpController.Slots[Blinkblade.ID]=new PartySlotID(2);

   FHMultiplayerUtils.CharacterOwners.Clear();
   FHMultiplayerUtils.ClientCharacterRefs.Clear();
   FHMultiplayerUtils.SlotOwners.Clear();
   FHMultiplayerUtils.CharacterOwners[BannerSpear.ID]=HostId;
   FHMultiplayerUtils.CharacterOwners[Blinkblade.ID]=GuestId;
   FHMultiplayerUtils.ClientCharacterRefs[BannerSpear]=HostId;
   FHMultiplayerUtils.ClientCharacterRefs[Blinkblade]=GuestId;
   FHMultiplayerUtils.SlotOwners[new PartySlotID(1)]=new MultiplayerGameState.Player{ID=HostId};
   FHMultiplayerUtils.SlotOwners[new PartySlotID(2)]=new MultiplayerGameState.Player{ID=GuestId};

   Choreographer.Controller=MpController;
   Choreographer.CurrentPlayerId=HostId;

   View.GameController=Campaign;
   View.MultiplayerGameController=MpController;
   View.SelectedCharacter=BannerSpear;
   View.IsSoloGame=true;
   View.IsPartyLeader=true;
   View.PlayerID=HostId;

   EquipView.View=View;
   EquipView.Choreographer=Choreographer;
   EditView.View=View;
   EditView.Choreographer=Choreographer;
   ShopView.View=View;
   ShopView.Choreographer=Choreographer;
   CraftView.View=View;
   CraftView.Choreographer=Choreographer;
   AlchemistView.View=View;
   AlchemistView.Choreographer=Choreographer;
   ItemService._view=View;
   CraftService._view=View;
  }

  public MultiplayerGameController.Result Transfer(CharacterID from,CharacterID to,ItemID item,PlayerID? actor=null){
   return MpController.ExecuteCommand(new MultiplayerCommand{
    Name=LanItemTransfer.TransferItemCommand,
    PlayerID=actor??HostId,
    Parameters=new object[]{from,to,item}
   });
  }
 }

 static void Main(){
  I2.Loc.LocalizationManager.CurrentLanguageCode="zh-CN";
  GLOOM.LocalizationManager.Translations["CLASS_SPEAR"]="旗枪手";
  GLOOM.LocalizationManager.Translations["CLASS_BLINK"]="闪刃";
  GLOOM.LocalizationManager.Translations["CLASS_DRIFTER"]="漂泊者";
  GLOOM.LocalizationManager.Translations["ITEM_BOOTS"]="疾行靴";
  UIInfoTools.Instance=new UIInfoTools();
  AudioControllerUtils.PlayedSounds.Clear();

  bool enabled=true;
  var diagnostics=new List<string>();
  var harmony=new Harmony("test.frosthaven.lan.itemtransfer");
  LanItemTransfer.Install(harmony,typeof(LanItemTransferTests).Assembly,()=>enabled,diagnostics.Add);
  Require(diagnostics.Count==0,"install succeeds cleanly without diagnostics");

  // 0. Card enhancement slot click reset
  {
   var fx=new Fixture();
   fx.Choreographer.View=fx.View;
   FHMapChoreographer.Instance=fx.Choreographer;
   var control=fx.Campaign.EnhancementController=new Enhancer{Enabled=true};
   var hero=fx.BannerSpear;
   hero.ClassID=4;
   var slotDefA=new EnhacementSlot{Effect=1,SlotIndex=0,AbilityName="Attack"};
   var slotDefB=new EnhacementSlot{Effect=2,SlotIndex=1,AbilityName="Move"};
   var slotA=new CardEnhancementSlotState{AbilityIndex=0,SlotIndex=0,SlotDef=slotDefA,EnhancementID=new CardEnhancementTypeID{ID="AddOne"}};
   var slotB=new CardEnhancementSlotState{AbilityIndex=1,SlotIndex=0,SlotDef=slotDefB,EnhancementID=new CardEnhancementTypeID{ID="Jump"}};
   var card=new ClassCardState(5,4,"Javelin");
   card.EnhancedSlots.AddRange(new[]{slotA,slotB});
   var otherClassCard=new ClassCardState(7,3,"Other");
   otherClassCard.EnhancedSlots.Add(new CardEnhancementSlotState{AbilityIndex=0,SlotIndex=0,SlotDef=slotDefA,EnhancementID=new CardEnhancementTypeID{ID="AddOne"}});
   hero.CardModifications.Add(card);

   var elem=new UICardEnhancementElement();
   elem.InitCache();
   elem.InitCache();
   Require(elem.m_Button.onClick.Listeners.Count==1,"enhancement element click bound once");

   var cardDto=new CardDTO{Id=5,NameLocKey="CARD_JAVELIN"};
   GLOOM.LocalizationManager.Translations["CARD_JAVELIN"]="投枪";
   var slotDtoA=new CardEnhancementSlotDTO{Effect=1,SlotIndex=0,AbilityName="Attack",InUse=true};
   var enhDtoA=new CardEnhancementDTO{ID="AddOne",NameLocalized="+1",Sloted=true};
   elem.Data=new UICardEnhancementElement.Params{card=cardDto,slot=slotDtoA,enhancement=enhDtoA};

   // Outside EnhancerViewState -> ignored
   elem.m_Button.onClick.Invoke();
   Require(fx.View.CurrentModalState==null,"slot reset only opens in enhancer view");

   fx.View.CurrentState=new EnhancerViewState();

   // Unenhanced slot -> ignored
   elem.Data=new UICardEnhancementElement.Params{
    card=cardDto,
    slot=new CardEnhancementSlotDTO{Effect=1,SlotIndex=0,AbilityName="Attack",InUse=false},
    enhancement=new CardEnhancementDTO{ID="AddOne",NameLocalized="+1",Sloted=false}
   };
   elem.m_Button.onClick.Invoke();
   Require(fx.View.CurrentModalState==null,"unenhanced slot does not open reset modal");

   // Already-enhanced slot -> opens GenericModalViewState
   elem.Data=new UICardEnhancementElement.Params{card=cardDto,slot=slotDtoA,enhancement=enhDtoA};
   elem.m_Button.onClick.Invoke();
   var modal=fx.View.CurrentModalState as GenericModalViewState;
   Require(modal!=null&&modal.CanCancel&&!modal.IsSyncPoint,"clicking enhanced slot opens confirmation modal");
   Require(modal.Title=="重置强化"&&modal.Text.Contains("投枪")&&modal.Text.Contains("+1")&&modal.Text.Contains("当前角色"),
    "temporary enhancement modal shows localized card, enhancement, and scope");

   // Cancel preserves both slots
   modal.OnResult(false);
   fx.View.CurrentModalState=null;
   Require(card.EnhancedSlots.Count==2&&fx.Choreographer.SubmittedCommands.Count==0,"cancel keeps slot untouched");

   // Clicking the same element again still opens modal, and confirm resets ONLY that slot
   elem.m_Button.onClick.Invoke();
   modal=fx.View.CurrentModalState as GenericModalViewState;
   Require(modal!=null,"re-clicking same enhanced slot opens modal again");
   modal.OnResult(true);
   fx.View.CurrentModalState=null;
   Require(card.EnhancedSlots.Count==1&&card.EnhancedSlots[0]==slotB&&hero.Gold==0,
    "confirm removes only clicked slot without refunding gold");

   // Shared (permanent) enhancements show class-wide scope and work for remaining slot
   control.Shared=new List<ClassCardState>{card,otherClassCard};
   elem.Data=new UICardEnhancementElement.Params{
    card=cardDto,
    slot=new CardEnhancementSlotDTO{Effect=2,SlotIndex=1,AbilityName="Move",InUse=true},
    enhancement=new CardEnhancementDTO{ID="Jump",NameLocalized="跳跃",Sloted=true}
   };
   elem.m_Button.onClick.Invoke();
   modal=fx.View.CurrentModalState as GenericModalViewState;
   Require(modal!=null&&modal.Text.Contains("同职业"),"permanent enhancement modal notes class-wide scope");
   modal.OnResult(true);
   fx.View.CurrentModalState=null;
   Require(card.EnhancedSlots.Count==0&&otherClassCard.EnhancedSlots.Count==1,"shared reset removes only target slot");

   // Server validation: duplicate reset, other class, disabled enhancer, ownership, out of downtime
   Action<int,int,int,string> sendReset=(cid,ai,si,eid)=>fx.MpController.ExecuteCommand(new MultiplayerCommand{
    Name=LanItemTransfer.ResetEnhancementSlotCommand,
    PlayerID=fx.HostId,
    Parameters=new object[]{hero.ID,cid,ai,si,eid}
   });
   ExpectThrows<FHMultiplayerException>(()=>sendReset(5,1,0,"Jump"),"duplicate slot reset rejected");
   ExpectThrows<FHMultiplayerException>(()=>sendReset(7,0,0,"AddOne"),"other class card rejected");
   card.EnhancedSlots.Add(slotA);
   control.Enabled=false;
   ExpectThrows<FHMultiplayerException>(()=>sendReset(5,0,0,"AddOne"),"disabled enhancer rejected");
   control.Enabled=true;
   fx.CampaignState.Outpost.Phase=OutpostPhase.Event;
   ExpectThrows<FHMultiplayerException>(()=>sendReset(5,0,0,"AddOne"),"non-downtime slot reset rejected");
   fx.CampaignState.Outpost.Phase=OutpostPhase.Downtime;
   fx.MpState.Players.Add(new MultiplayerGameState.Player{ID=fx.GuestId});
   ExpectThrows<FHMultiplayerException>(()=>fx.MpController.ExecuteCommand(new MultiplayerCommand{
    Name=LanItemTransfer.ResetEnhancementSlotCommand,
    PlayerID=fx.GuestId,
    Parameters=new object[]{hero.ID,5,0,0,"AddOne"}
   }),"non-owner player rejected");
   FHMapChoreographer.Instance=null;
  }

  {
   var fx=new Fixture();
   string[] fields={"Lumber","Metal","Hide","Arrowvine","Axenut","Corpsecap","Flamefruit","Rockroot","Snowthistle"};
   Action<int,int> click=(code,button)=>LanItemTransfer.SubmitResource(fx.View,fx.Choreographer,code,button);
   click(0,1); click(0,2);
   Require(fx.Choreographer.SubmittedCommands.Count==0,"ignore non-left clicks");
   click(0,0); click(0,0);
   Require(fx.BannerSpear.Gold==200&&fx.Blinkblade.Gold==0,"only selected character gets gold");
   for(int i=0;i<fields.Length;i++){
    var field=typeof(OutpostResources).GetField(fields[i]);
    for(int n=1;n<=2;n++){
     click(1+i,0);
     Require((int)field.GetValue(fx.CampaignState.Outpost.Resources)==(i>=3?10*n:0),"shared "+fields[i]);
     Require((int)field.GetValue(fx.BannerSpear.Resources)==(i<3?10*n:0),"personal "+fields[i]);
    }
   }
   Require(fx.MpController.PostProcessedCommands.Count==20,"one campaign result per left click");
   fx.MpState.Players.Add(new MultiplayerGameState.Player{ID=fx.GuestId});
   fx.View.IsSoloGame=false;
   fx.View.SelectedCharacter=fx.Blinkblade;
   click(0,0);
   Require(fx.Blinkblade.Gold==0,"cannot click another player's character");
   Action<int> send=code=>fx.MpController.ExecuteCommand(new MultiplayerCommand{
    Name=LanItemTransfer.ResourceCommand,PlayerID=fx.HostId,Parameters=new object[]{code,fx.Blinkblade.ID}
   });
   ExpectThrows<FHMultiplayerException>(()=>send(0),"server enforces ownership");
   foreach(int invalid in new[]{-1,10,20})ExpectThrows<FHMultiplayerException>(()=>send(invalid),"unknown resource");
   fx.View.PlayerID=fx.Choreographer.CurrentPlayerId=fx.GuestId;
   click(0,0);
   Require(fx.Blinkblade.Gold==100,"guest controls assigned character");
   fx.CampaignState.Outpost.Phase=OutpostPhase.Event;
   click(4,0);
   ExpectThrows<FHMultiplayerException>(()=>send(4),"reject stale downtime command");
   Require(fx.CampaignState.Outpost.Resources.Arrowvine==20,"no change outside downtime");
  }

  // Queue both players' intents before either sees an updated total.
  // The game drains the server queue serially, then clients replay pending commands.
  foreach(bool guestFirst in new[]{false,true}){
   var fx=new Fixture();
   fx.MpState.Players.Add(new MultiplayerGameState.Player{ID=fx.GuestId});
   var pending=new List<MultiplayerCommand>();
   for(int i=0;i<100;i++){
    foreach(var player in new[]{fx.HostId,fx.GuestId}){
     pending.Add(new MultiplayerCommand{
      Name=LanItemTransfer.ResourceCommand,PlayerID=player,Parameters=new object[]{4}
     });
    }
   }
   if(guestFirst)pending.Reverse();
   var outpost=fx.CampaignState.Outpost;
   outpost.Resources.Arrowvine=7;
   outpost.Resources.Axenut=3;
   var before=outpost.Resources;
   fx.MpController.ExecuteCommand(pending[1]);
   Require(outpost.Resources.Arrowvine==17,"local prediction adds ten");
   outpost.Resources=before;
   foreach(var command in pending)fx.MpController.ExecuteCommand(command);
   Require(outpost.Resources.Arrowvine==2007&&outpost.Resources.Axenut==3,
    "interleaved herb commands accumulate after prediction rollback, guest first: "+guestFirst);
  }

  // 1. Tucked item transfer between InParty characters
  {
   var fx=new Fixture();
   fx.BannerSpear.TuckedItemIDs.Add(fx.Boots.ID);
   var result=fx.Transfer(fx.BannerSpear.ID,fx.Blinkblade.ID,fx.Boots.ID);
   Require(!fx.BannerSpear.TuckedItemIDs.Contains(fx.Boots.ID),"source loses tucked item");
   Require(fx.Blinkblade.TuckedItemIDs.Contains(fx.Boots.ID),"target receives item in inventory");
   Require(!fx.Blinkblade.EquipedItemIDs.Contains(fx.Boots.ID),"transferred item is not auto-equipped");
   Require(result.CampaignResult.Events.OfType<CampaignEvent.CharacterLoseItem>().Any(e=>e.Character==fx.BannerSpear&&e.Item==fx.Boots&&e.Source=="transfer"),"emits CharacterLoseItem event");
   Require(result.CampaignResult.Events.OfType<CampaignEvent.CharacterGainItem>().Any(e=>e.Character==fx.Blinkblade&&e.Item==fx.Boots&&e.Source=="transfer"),"emits CharacterGainItem event");
   Require(fx.CharController.UpdatedPersonalQuests.Contains(fx.BannerSpear)&&fx.CharController.UpdatedPersonalQuests.Contains(fx.Blinkblade),"updates personal quests for both characters");
   Require(fx.CharController.SmallItemLimitChecks.Contains(fx.BannerSpear),"rechecks small item limit on source");
   Require(fx.MpController.PostProcessedCommands.Contains(LanItemTransfer.TransferItemCommand),"calls PostProcessCampaignCommand");
   Require(fx.MpController.ExecutedStockCommands.Count==0,"custom command skips stock ExecuteCommand body");
  }

  // 2. Equipped item transfer & hand-slot enforcement
  {
   var fx=new Fixture();
   fx.BannerSpear.EquipedItemIDs.Add(fx.Boots.ID);
   fx.BannerSpear.EquipedItemIDs.Add(fx.Sword.ID);
   fx.BannerSpear.EquipedItemIDs.Add(fx.Shield.ID);
   fx.BannerSpear.EquipedItemIDs.Add(fx.Dagger.ID);
   // Standard hand slot limit is 2 (GetMaxOneHandSlots=1 -> 1+1=2), so Dagger should be auto-unequipped when Boots is transferred out
   var result=fx.Transfer(fx.BannerSpear.ID,fx.RosterDrifter.ID,fx.Boots.ID);
   Require(!fx.BannerSpear.EquipedItemIDs.Contains(fx.Boots.ID)&&!fx.BannerSpear.TuckedItemIDs.Contains(fx.Boots.ID),"source loses equipped item");
   Require(fx.RosterDrifter.TuckedItemIDs.Contains(fx.Boots.ID),"created roster character receives transferred item");
   Require(!fx.BannerSpear.EquipedItemIDs.Contains(fx.Dagger.ID)&&fx.BannerSpear.TuckedItemIDs.Contains(fx.Dagger.ID),"hand-slot overflow unequipped on source");
   Require(result.CampaignResult.Events.OfType<CampaignEvent.CharacterUnequipItem>().Any(e=>e.Item==fx.Dagger),"overflow unequip recorded in result");
  }

  // 3. Invalid targets & outpost-only enforcement (unwrapped FHGameException)
  {
   var fx=new Fixture();
   fx.BannerSpear.TuckedItemIDs.Add(fx.Boots.ID);
   ExpectThrows<FHGameException>(()=>fx.Transfer(fx.BannerSpear.ID,fx.BannerSpear.ID,fx.Boots.ID),"rejects self transfer");
   ExpectThrows<FHGameException>(()=>fx.Transfer(fx.BannerSpear.ID,fx.RetiredDeathwalker.ID,fx.Boots.ID),"rejects retired target");
   ExpectThrows<FHGameException>(()=>fx.Transfer(fx.BannerSpear.ID,fx.CreatingGeminate.ID,fx.Boots.ID),"rejects character in creation");
   ExpectThrows<FHGameException>(()=>fx.Transfer(fx.BannerSpear.ID,fx.Blinkblade.ID,fx.Potion.ID),"rejects item not owned by source");

   fx.Blinkblade.EquipedItemIDs.Add(fx.Boots.ID);
   ExpectThrows<FHGameException>(()=>fx.Transfer(fx.BannerSpear.ID,fx.Blinkblade.ID,fx.Boots.ID),"rejects duplicate item already owned by target (unwrapped FHGameException)");

   fx.CampaignState.Outpost.Phase=OutpostPhase.Event;
   ExpectThrows<FHGameException>(()=>fx.Transfer(fx.BannerSpear.ID,fx.RosterDrifter.ID,fx.Boots.ID),"rejects transfer outside Outpost Downtime phase");

   fx.CampaignState.Outpost.Phase=OutpostPhase.Downtime;
   fx.CampaignState.PartyTravelState=CampaignState.PartyTravelStateType.InScenario;
   ExpectThrows<FHGameException>(()=>fx.Transfer(fx.BannerSpear.ID,fx.RosterDrifter.ID,fx.Boots.ID),"rejects transfer while not WaitingInOutpost");

   fx.CampaignState.PartyTravelState=CampaignState.PartyTravelStateType.WaitingInOutpost;
   fx.CampaignState.UnresolvedAttack=true;
   ExpectThrows<FHGameException>(()=>fx.Transfer(fx.BannerSpear.ID,fx.RosterDrifter.ID,fx.Boots.ID),"rejects transfer during unresolved outpost attack");
  }

  // 4. Multiplayer ownership checks (own characters + uncontrolled roster/unassigned characters)
  {
   var fx=new Fixture();
   fx.MpState.Players.Add(new MultiplayerGameState.Player{ID=fx.GuestId});
   fx.BannerSpear.TuckedItemIDs.Add(fx.Boots.ID);
   fx.Blinkblade.TuckedItemIDs.Add(fx.Potion.ID);
   fx.RosterDrifter.TuckedItemIDs.Add(fx.Sword.ID);
   fx.RosterDrifter.TuckedItemIDs.Add(fx.Shield.ID);

   ExpectThrows<FHMultiplayerException>(()=>fx.Transfer(fx.BannerSpear.ID,fx.Blinkblade.ID,fx.Boots.ID,fx.GuestId),"guest cannot transfer from host's party character");
   ExpectThrows<FHMultiplayerException>(()=>fx.Transfer(fx.BannerSpear.ID,fx.Blinkblade.ID,fx.Boots.ID,new PlayerID(99)),"unknown player rejected with unwrapped FHMultiplayerException");

   // Guest owns Blinkblade -> allowed to transfer out of Blinkblade to anyone
   fx.Transfer(fx.Blinkblade.ID,fx.RosterDrifter.ID,fx.Potion.ID,fx.GuestId);
   Require(fx.RosterDrifter.TuckedItemIDs.Contains(fx.Potion.ID),"guest can transfer from own character to roster character");

   // Roster character has no controlling player -> both guest and host can transfer out of it
   fx.Transfer(fx.RosterDrifter.ID,fx.Blinkblade.ID,fx.Shield.ID,fx.GuestId);
   Require(!fx.RosterDrifter.TuckedItemIDs.Contains(fx.Shield.ID)&&fx.Blinkblade.TuckedItemIDs.Contains(fx.Shield.ID),"guest can transfer from uncontrolled roster character");

   fx.Transfer(fx.RosterDrifter.ID,fx.BannerSpear.ID,fx.Sword.ID,fx.HostId);
   Require(!fx.RosterDrifter.TuckedItemIDs.Contains(fx.Sword.ID)&&fx.BannerSpear.TuckedItemIDs.Contains(fx.Sword.ID),"host can transfer from uncontrolled roster character");

   // Unassigned party slot (slot has no owner) -> any player can transfer out of it
   FHMultiplayerUtils.SlotOwners.Remove(new PartySlotID(1));
   fx.Transfer(fx.BannerSpear.ID,fx.Blinkblade.ID,fx.Boots.ID,fx.GuestId);
   Require(!fx.BannerSpear.TuckedItemIDs.Contains(fx.Boots.ID)&&fx.Blinkblade.TuckedItemIDs.Contains(fx.Boots.ID),"guest can transfer from unassigned party slot character");
   FHMultiplayerUtils.SlotOwners[new PartySlotID(1)]=new MultiplayerGameState.Player{ID=fx.HostId};

   // Authoritative server state holds cloned CharacterState instances not present in ClientCharacterRefs
   var serverBanner=new CharacterState(fx.BannerSpear.ID.ID,"Anya",CharacterPartyStateType.InParty,fx.BannerSpear.ClassDef,fx.Repo);
   var serverBlink=new CharacterState(fx.Blinkblade.ID.ID,"Bram",CharacterPartyStateType.InParty,fx.Blinkblade.ClassDef,fx.Repo);
   serverBanner.TuckedItemIDs.Add(fx.Boots.ID);
   serverBlink.TuckedItemIDs.Add(fx.Dagger.ID);
   var serverState=new CampaignState();
   serverState.AllCharacters.AddRange(new[]{serverBanner,serverBlink});
   var serverCharCtrl=new CharacterController();
   var serverCampaign=new CampaignController{State=serverState,DefRepository=fx.Repo,CharacterController=serverCharCtrl};
   serverCharCtrl.Campaign=serverCampaign;
   var serverMp=new MultiplayerGameController{CampaignController=serverCampaign,GameState=fx.MpState,DefRepository=fx.Repo};
   serverMp.Slots[serverBanner.ID]=new PartySlotID(1);
   serverMp.Slots[serverBlink.ID]=new PartySlotID(2);
   Require(!FHMultiplayerUtils.PlayerOwnsCharacter(serverMp,fx.HostId,serverBanner),"cloned server CharacterState is not reference-equal to client controllable");
   serverMp.ExecuteCommand(new MultiplayerCommand{
    Name=LanItemTransfer.TransferItemCommand,
    PlayerID=fx.HostId,
    Parameters=new object[]{serverBanner.ID,serverBlink.ID,fx.Boots.ID}
   });
   Require(!serverBanner.TuckedItemIDs.Contains(fx.Boots.ID)&&serverBlink.TuckedItemIDs.Contains(fx.Boots.ID),"server transfer from host succeeds via CharacterID ownership check");
   serverMp.ExecuteCommand(new MultiplayerCommand{
    Name=LanItemTransfer.TransferItemCommand,
    PlayerID=fx.GuestId,
    Parameters=new object[]{serverBlink.ID,serverBanner.ID,fx.Dagger.ID}
   });
   Require(!serverBlink.TuckedItemIDs.Contains(fx.Dagger.ID)&&serverBanner.TuckedItemIDs.Contains(fx.Dagger.ID),"server transfer from guest succeeds via CharacterID ownership check");
   ExpectThrows<FHMultiplayerException>(()=>serverMp.ExecuteCommand(new MultiplayerCommand{
    Name=LanItemTransfer.TransferItemCommand,
    PlayerID=fx.GuestId,
    Parameters=new object[]{serverBanner.ID,serverBlink.ID,fx.Dagger.ID}
   }),"server still rejects guest transferring host character");
  }

  // 5. UI integration: CharacterEquipmentViewState + ShopViewState tooltips, right-click, modal, sorting, duplicate guard
  {
   var fx=new Fixture();
   fx.BannerSpear.TuckedItemIDs.Add(fx.Boots.ID);
   fx.BannerSpear.EquipedItemIDs.Add(fx.Sword.ID);
   fx.Blinkblade.TuckedItemIDs.Add(fx.Boots.ID); // already owns Boots
   AudioControllerUtils.PlayedSounds.Clear();

   // Repeated OnShow does not duplicate delegate binding
   fx.EquipView.OnShow();
   fx.EquipView.OnShow();
   Require(fx.EquipView._inventoryElementInteractions.OnRightClick!=null&&fx.EquipView._inventoryElementInteractions.OnRightClick.GetInvocationList().Length==1,"equipment inventory right-click bound once");
   Require(fx.EquipView._equipmentElementInteractions.OnRightClick!=null&&fx.EquipView._equipmentElementInteractions.OnRightClick.GetInvocationList().Length==1,"equipment slot right-click bound once");

   fx.ShopView.OnShow();
   fx.ShopView.OnShow();
   Require(fx.ShopView._heroInventoryElementInteractions.OnRightClick!=null&&fx.ShopView._heroInventoryElementInteractions.OnRightClick.GetInvocationList().Length==1,"shop inventory right-click bound once");
   Require(fx.ShopView._equipmentElementInteractions.OnRightClick!=null&&fx.ShopView._equipmentElementInteractions.OnRightClick.GetInvocationList().Length==1,"shop equipment right-click bound once");

   // Tooltip appends localized action hint for owned items in Outpost Downtime
   var bootsDto=new ItemDataDTO{ID=fx.Boots.ID,NameLocalized="疾行靴"};
   var invTip=fx.EquipView.InventoryTooltipParams(bootsDto);
   Require(invTip.Data.Hints.Length==2&&invTip.Data.Hints[1].Text=="<sprite name=RightKey> 转移装备"&&invTip.Data.Hints[1].IsAction,"equipment inventory tooltip appends zh-CN transfer hint");

   var swordDto=new ItemDataDTO{ID=fx.Sword.ID,NameLocalized="粗糙长矛"};
   var eqTip=fx.ShopView.EquipmentTooltipData(swordDto);
   Require(eqTip.Data.Hints!=null&&eqTip.Data.Hints.Length==1&&eqTip.Data.Hints[0].Text=="<sprite name=RightKey> 转移装备","shop equipment tooltip appends hint even when Hints started null");

   // Unowned item (e.g. shop item) gets no transfer hint
   var unownedTip=fx.ShopView.GetInventoryTooltipParams(new ItemDataDTO{ID=fx.Potion.ID,NameLocalized="治疗药水"});
   Require(unownedTip.Data.Hints.Length==1,"unowned item does not get transfer hint");

   // Empty inventory slot ignores right-click
   fx.EquipView._inventoryElementInteractions.OnRightClick(new UIOutpostItemElement{ItemID=fx.Boots.ID,ItemData=bootsDto,IsEmpty=true});
   Require(fx.View.PushedModals.Count==0,"empty slot right-click does not open modal");

   // Right-click inventory item opens modal with InParty before Roster and disabled duplicate entry
   fx.EquipView._inventoryElementInteractions.OnRightClick(new UIOutpostItemElement{ItemID=fx.Boots.ID,ItemData=bootsDto,IsEmpty=false});
   Require(fx.View.PushedModals.Count==1&&fx.View.PushedAvoidDuplicates[0],"right-click pushes transfer modal with avoidDuplicates=true");
   var modal=(GenericListModalViewState)fx.View.PushedModals[0];
   Require(modal.Title=="转移装备","modal title localized");
   Require(modal.Items.Count==2,"modal excludes self, retired, and creating characters");
   Require(modal.Items[0].Text=="Bram (闪刃) (已拥有)"&&!modal.Items[0].Enabled,"already-owning party member listed first and disabled");
   Require(modal.Items[1].Text=="Cora (漂泊者) [待命]"&&modal.Items[1].Enabled,"eligible roster member tagged and enabled");
   Require(modal.SelectedIndex==1,"first enabled recipient preselected");
   Require(modal.ConfirmButton=="转移"&&modal.CancelButton=="取消","confirm and cancel buttons localized");

   // Duplicate right-click while modal is already open is ignored
   fx.EquipView._inventoryElementInteractions.OnRightClick(new UIOutpostItemElement{ItemID=fx.Boots.ID,ItemData=bootsDto,IsEmpty=false});
   Require(fx.View.PushedModals.Count==1,"does not open second modal while transfer modal is open");

   // Cancel does nothing
   fx.View.CurrentModalState=null;
   modal.OnResult(null);
   Require(fx.Choreographer.SubmittedCommands.Count==0,"cancelling modal submits no command");

   // Confirm executes end-to-end transfer and plays audio
   modal.OnResult(modal.Items[1]);
   Require(fx.Choreographer.SubmittedCommands.Count==1&&fx.Choreographer.SubmittedCommands[0]==LanItemTransfer.TransferItemCommand,"confirm submits TransferItemCommand via Choreographer");
   Require(!fx.BannerSpear.TuckedItemIDs.Contains(fx.Boots.ID)&&fx.RosterDrifter.TuckedItemIDs.Contains(fx.Boots.ID),"end-to-end modal confirm moves item to roster character");
   Require(AudioControllerUtils.PlayedSounds.Count==1&&AudioControllerUtils.PlayedSounds[0]=="UI_Item_Unequip","confirm plays item transfer audio");

   // Equipped item right-click in ShopViewState shows equipped warning copy and transfers
   fx.ShopView._equipmentElementInteractions.OnRightClick(swordDto);
   Require(fx.View.PushedModals.Count==2,"shop equipment right-click opens modal");
   var equipModal=(GenericListModalViewState)fx.View.PushedModals[1];
   Require(equipModal.Text.Contains("卸下"),"equipped item modal mentions unequipping");
   fx.View.CurrentModalState=null;
   equipModal.OnResult(equipModal.Items[0]);
   Require(!fx.BannerSpear.EquipedItemIDs.Contains(fx.Sword.ID)&&fx.Blinkblade.TuckedItemIDs.Contains(fx.Sword.ID),"shop equipment right-click transfers equipped item");

   // When all recipients already own the item, ConfirmButton is null and CancelButton is Close
   fx.BannerSpear.TuckedItemIDs.Add(fx.Potion.ID);
   fx.Blinkblade.TuckedItemIDs.Add(fx.Potion.ID);
   fx.RosterDrifter.TuckedItemIDs.Add(fx.Potion.ID);
   fx.EquipView._inventoryElementInteractions.OnRightClick(new UIOutpostItemElement{
    ItemID=fx.Potion.ID,
    ItemData=new ItemDataDTO{ID=fx.Potion.ID,NameLocalized="治疗药水"},
    IsEmpty=false
   });
   var fullModal=(GenericListModalViewState)fx.View.PushedModals[2];
   Require(fullModal.SelectedIndex==-1&&fullModal.ConfirmButton==null&&fullModal.CancelButton=="关闭","modal disables confirm and shows Close when every recipient owns item");
   fx.View.CurrentModalState=null;

   // Outside outpost hides hint and ignores right-click
   fx.CampaignState.Outpost.Phase=OutpostPhase.TimePassage;
   var outsideTip=fx.EquipView.InventoryTooltipParams(new ItemDataDTO{ID=fx.Potion.ID,NameLocalized="治疗药水"});
   Require(outsideTip.Data.Hints.Length==1,"outside outpost hides tooltip transfer hint");
   fx.EquipView._inventoryElementInteractions.OnRightClick(new UIOutpostItemElement{
    ItemID=fx.Potion.ID,
    ItemData=new ItemDataDTO{ID=fx.Potion.ID,NameLocalized="治疗药水"},
    IsEmpty=false
   });
   Require(fx.View.PushedModals.Count==3,"outside outpost ignores right-click");

   // Multiplayer non-owner hides hint
   fx.CampaignState.Outpost.Phase=OutpostPhase.Downtime;
   fx.View.IsSoloGame=false;
   fx.View.IsPartyLeader=false;
   fx.View.PlayerID=fx.GuestId;
   fx.View.SelectedCharacter=fx.BannerSpear; // owned by HostId
   var nonOwnerTip=fx.EquipView.InventoryTooltipParams(new ItemDataDTO{ID=fx.Potion.ID,NameLocalized="治疗药水"});
   Require(nonOwnerTip.Data.Hints.Length==1,"multiplayer guest viewing host character does not see transfer hint");
  }

  // 5b. EditCharacterViewState (including _readOnly and _overrideCharacterDTO) + CraftingViewState
  {
   var fx=new Fixture();
   fx.BannerSpear.TuckedItemIDs.Add(fx.Boots.ID);
   fx.BannerSpear.EquipedItemIDs.Add(fx.Sword.ID);
   fx.RosterDrifter.TuckedItemIDs.Add(fx.Dagger.ID);

   fx.EditView.OnShow();
   fx.EditView.OnShow();
   Require(fx.EditView._heroInventoryElementInteractions.OnRightClick!=null&&fx.EditView._heroInventoryElementInteractions.OnRightClick.GetInvocationList().Length==1,"edit character inventory right-click bound once");
   Require(fx.EditView._equipmentElementInteractions.OnRightClick!=null&&fx.EditView._equipmentElementInteractions.OnRightClick.GetInvocationList().Length==1,"edit character equipment right-click bound once");

   var bootsDto=new ItemDataDTO{ID=fx.Boots.ID,NameLocalized="疾行靴"};
   var editInvTip=fx.EditView.InventoryTooltipParams(bootsDto);
   Require(editInvTip.Data.Hints.Length==2&&editInvTip.Data.Hints[1].Text=="<sprite name=RightKey> 转移装备","edit character inventory tooltip appends transfer hint");
   var swordDto=new ItemDataDTO{ID=fx.Sword.ID,NameLocalized="粗糙长矛"};
   var editEqTip=fx.EditView.EquipmentTooltipParams(swordDto);
   Require(editEqTip.Data.Hints.Length==2&&editEqTip.Data.Hints[1].Text=="<sprite name=RightKey> 转移装备","edit character equipment tooltip appends transfer hint");

   // Read-only EditCharacterViewState with _dontRefresh=true (e.g. retired/static inspect) suppresses hint and right-click
   fx.EditView._readOnly=true;
   fx.EditView._dontRefresh=true;
   fx.EditView.OnShow();
   Require(fx.EditView.EquipmentInventoryView.LastParams.ElementInteractionEvents==null&&fx.EditView.EquipmentInventoryView.LastParams.TooltipParams==null,"non-refreshing read-only edit view keeps stock null inventory hooks");
   Require(fx.EditView.EquipmentContainer._interactionEvents==null,"non-refreshing read-only edit view keeps stock null equipment interactions");
   Require(fx.EditView.InventoryTooltipParams(bootsDto).Data.Hints.Length==1,"non-refreshing read-only edit view omits transfer hint");
   fx.EditView._heroInventoryElementInteractions.OnRightClick(new UIOutpostItemElement{ItemID=fx.Boots.ID,ItemData=bootsDto,IsEmpty=false});
   Require(fx.View.PushedModals.Count==0,"non-refreshing read-only edit view ignores right-click");

   // Real Frosthaven flow: opening a roster character from ManageRosterViewState opens EditCharacterViewState with _readOnly=true, _dontRefresh=false, _overrideCharacterDTO=rosterChar
   fx.RosterDrifter.EquipedItemIDs.Add(fx.Shield.ID);
   fx.EditView._readOnly=true;
   fx.EditView._dontRefresh=false;
   fx.EditView._overrideCharacterDTO=new CharacterDataDTO{CharacterID=fx.RosterDrifter.ID,Name="Cora"};
   var daggerDto=new ItemDataDTO{ID=fx.Dagger.ID,NameLocalized="铁匕首"};
   var shieldDto=new ItemDataDTO{ID=fx.Shield.ID,NameLocalized="鸢盾"};
   var rosterEquipSlot=new UIOutpostEquipmentItemElement{Data=shieldDto};
   fx.EditView.EquipmentContainer._equipmentSlots.Add(rosterEquipSlot);

   // Test as multiplayer guest (non-leader) viewing an uncontrolled roster character in Outpost Downtime
   fx.MpState.Players.Add(new MultiplayerGameState.Player{ID=fx.GuestId});
   fx.View.IsSoloGame=false;
   fx.View.IsPartyLeader=false;
   fx.View.PlayerID=fx.GuestId;
   fx.Choreographer.CurrentPlayerId=fx.GuestId;

   fx.EditView.OnShow();
   Require(fx.EditView.EquipmentInventoryView.LastParams.ElementInteractionEvents==fx.EditView._heroInventoryElementInteractions,"read-only roster edit view injects inventory interactions for transfer");
   Require(fx.EditView.EquipmentInventoryView.LastParams.TooltipParams!=null,"read-only roster edit view injects inventory tooltip callback for transfer");
   Require(fx.EditView.EquipmentContainer._interactionEvents==fx.EditView._equipmentElementInteractions,"read-only roster edit view injects equipment interactions for transfer");
   Require(rosterEquipSlot._onRightClick!=null,"read-only roster edit view wires equipment slot right-click");

   // Read-only tooltips show ONLY the transfer hint (no misleading Equip/Unequip hint)
   var rosterInvTip=fx.EditView.EquipmentInventoryView.LastParams.TooltipParams(daggerDto);
   Require(rosterInvTip.Data.Hints.Length==1&&rosterInvTip.Data.Hints[0].Text=="<sprite name=RightKey> 转移装备","read-only roster inventory tooltip shows only transfer hint");
   var rosterEqTip=fx.EditView.EquipmentTooltipParams(shieldDto);
   Require(rosterEqTip.Data.Hints.Length==1&&rosterEqTip.Data.Hints[0].Text=="<sprite name=RightKey> 转移装备","read-only roster equipment tooltip shows only transfer hint");
   Require(fx.EditView.InventoryTooltipParams(bootsDto).Data.Hints.Length==1&&fx.EditView.InventoryTooltipParams(bootsDto).Data.Hints[0].Text=="Equip","override roster character does not see transfer hint for SelectedCharacter's item");

   // Guest transfers tucked item from roster character via inventory right-click
   fx.EditView.EquipmentInventoryView.LastParams.ElementInteractionEvents.OnRightClick(new UIOutpostItemElement{ItemID=fx.Dagger.ID,ItemData=daggerDto,IsEmpty=false});
   Require(fx.View.PushedModals.Count==1,"guest right-click on read-only roster inventory opens transfer modal");
   var rosterModal=(GenericListModalViewState)fx.View.PushedModals[0];
   fx.View.CurrentModalState=null;
   rosterModal.OnResult(rosterModal.Items[0]); // BannerSpear (InParty)
   Require(!fx.RosterDrifter.TuckedItemIDs.Contains(fx.Dagger.ID)&&fx.BannerSpear.TuckedItemIDs.Contains(fx.Dagger.ID),"guest transfers tucked item from read-only roster character");

   // Guest transfers equipped item from roster character via equipment slot right-click
   rosterEquipSlot.TriggerRightClick();
   Require(fx.View.PushedModals.Count==2,"guest right-click on read-only roster equipment slot opens transfer modal");
   var rosterEqModal=(GenericListModalViewState)fx.View.PushedModals[1];
   fx.View.CurrentModalState=null;
   rosterEqModal.OnResult(rosterEqModal.Items[1]); // Blinkblade (InParty)
   Require(!fx.RosterDrifter.EquipedItemIDs.Contains(fx.Shield.ID)&&fx.Blinkblade.TuckedItemIDs.Contains(fx.Shield.ID),"guest transfers equipped item from read-only roster character");

   // Guest viewing host's owned character in read-only EditCharacterViewState still gets no transfer hooks
   fx.EditView._overrideCharacterDTO=new CharacterDataDTO{CharacterID=fx.BannerSpear.ID,Name="Ayla"};
   fx.EditView.OnShow();
   Require(fx.EditView.EquipmentInventoryView.LastParams.ElementInteractionEvents==null&&fx.EditView.EquipmentInventoryView.LastParams.TooltipParams==null,"guest viewing host character in read-only edit view keeps null inventory hooks");
   Require(fx.EditView.EquipmentContainer._interactionEvents==null,"guest viewing host character in read-only edit view keeps null equipment interactions");

   // Restore solo view for remaining sub-checks
   fx.View.IsSoloGame=true;
   fx.View.IsPartyLeader=true;
   fx.View.PlayerID=fx.HostId;
   fx.Choreographer.CurrentPlayerId=fx.HostId;
   fx.EditView._readOnly=false;
   fx.EditView._overrideCharacterDTO=null;

   // CraftingViewState inventory tooltip and right-click
   fx.CraftView.OnShow();
   fx.CraftView.OnShow();
   Require(fx.CraftView._heroInventoryElementInteractions.OnRightClick!=null&&fx.CraftView._heroInventoryElementInteractions.OnRightClick.GetInvocationList().Length==1,"crafting inventory right-click bound once");
   Require(fx.CraftView.InventoryTooltipParams(bootsDto).Data.Hints.Length==2,"crafting inventory tooltip appends transfer hint");
   fx.CraftView._heroInventoryElementInteractions.OnRightClick(new UIOutpostItemElement{ItemID=fx.Boots.ID,ItemData=bootsDto,IsEmpty=false});
   Require(fx.View.PushedModals.Count==3,"crafting inventory right-click opens transfer modal");
   var craftModal=(GenericListModalViewState)fx.View.PushedModals[2];
   fx.View.CurrentModalState=null;
   craftModal.OnResult(craftModal.Items[0]);
   Require(!fx.BannerSpear.TuckedItemIDs.Contains(fx.Boots.ID)&&fx.Blinkblade.TuckedItemIDs.Contains(fx.Boots.ID),"crafting right-click transfer moves item");

   // UIEquipmentContainerElement.Init wires center equipment & small-item slot right-click
   fx.EditView._overrideCharacterDTO=null;
   fx.BannerSpear.EquipedItemIDs.Add(fx.Potion.ID);
   var container=new FHGUI.Elements.UIEquipmentContainerElement();
   var swordSlot=new UIOutpostEquipmentItemElement{Data=swordDto};
   var emptySlot=new UIOutpostEquipmentItemElement{Data=null};
   var smallSlot=new UIOutpostEquipmentItemElement{Data=new ItemDataDTO{ID=fx.Potion.ID,NameLocalized="治疗药水"}};
   container._equipmentSlots.Add(swordSlot);
   container._equipmentSlots.Add(emptySlot);
   container._smallItems.Add(smallSlot);
   container.Init(null,3,2,3,2,null,fx.EditView._equipmentElementInteractions);
   Require(swordSlot._onRightClick!=null&&smallSlot._onRightClick!=null&&emptySlot._onRightClick==null,"equipment container Init wires right-click only on populated slots");
   swordSlot.TriggerRightClick();
   Require(fx.View.PushedModals.Count==4,"center equipment slot right-click opens transfer modal");
   fx.View.CurrentModalState=null;
   container.Init(null,3,2,3,2,null,null);
   Require(swordSlot._onRightClick==null,"equipment container Init with null interactions leaves right-click unbound");
  }

  // 5c. Item borrowing from idle/roster characters in Shop, Crafting, and Alchemist
  {
   var fx=new Fixture();
   I2.Loc.LocalizationManager.CurrentLanguageCode="zh-CN";
   AudioControllerUtils.PlayedSounds.Clear();

   // Roster character holds Boots (equipped, purchasable), Sword (tucked, craftable), and Potion (tucked, brewable).
   // Active party teammate Blinkblade holds Shield (purchasable) and Dagger (craftable).
   fx.RosterDrifter.EquipedItemIDs.Add(fx.Boots.ID);
   fx.RosterDrifter.TuckedItemIDs.Add(fx.Sword.ID);
   fx.RosterDrifter.TuckedItemIDs.Add(fx.Potion.ID);
   fx.Blinkblade.TuckedItemIDs.Add(fx.Shield.ID);
   fx.Blinkblade.TuckedItemIDs.Add(fx.Dagger.ID);

   // Shop list supplements out-of-stock purchasable items (both roster-held Boots and party-held Shield) with Quantity=0,
   // including when stacked=true (as called by ShopViewState.GetParams).
   fx.ItemService.StockItems.Clear();
   var shopItems=fx.ItemService.GetPurchasableItems(fx.BannerSpear,true).ToList();
   Require(shopItems.Count==2,"shop supplements out-of-stock purchasable items held by other characters when stacked=true");
   var shopBoots=shopItems.Single(d=>d.ID.Equals(fx.Boots.ID));
   var shopShield=shopItems.Single(d=>d.ID.Equals(fx.Shield.ID));
   Require(shopBoots.Quantity==0&&shopBoots.MaxQuantity==2&&!shopBoots.CanBuy&&shopBoots.ShowCost,"supplemented shop Boots marked Quantity=0, MaxQuantity=2, CanBuy=false, ShowCost=true");
   Require(shopShield.Quantity==0&&shopShield.MaxQuantity==2&&!shopShield.CanBuy,"supplemented shop Shield marked Quantity=0, MaxQuantity=2, CanBuy=false");

   // Character creation (PartyState=CreationProcess) and travelling merchant do not supplement out-of-stock items
   Require(fx.ItemService.GetPurchasableItems(fx.CreatingGeminate,true).Count()==0,"character creation shop does not supplement out-of-stock items");
   fx.ItemService.IsTravellingMerchant=true;
   Require(fx.ItemService.GetPurchasableItems(fx.BannerSpear,true).Count()==0,"travelling merchant does not supplement out-of-stock items");
   fx.ItemService.IsTravellingMerchant=false;

   // Crafting list supplements out-of-stock craftable items (Sword on roster, Dagger in party) without duplicating in-stock items
   fx.CraftService.StockItems.Clear();
   fx.CraftService.StockItems.Add(new ItemDataDTO{ID=fx.Sword.ID,NameLocalized="粗糙长矛",Quantity=1,MaxQuantity=2,CanBuy=true});
   var craftItems=fx.CraftService.GetCraftableItems(fx.BannerSpear,true);
   Require(craftItems.Count==2,"crafting keeps in-stock Sword and supplements out-of-stock Dagger");
   Require(craftItems.Single(d=>d.ID.Equals(fx.Sword.ID)).Quantity==1,"in-stock crafting item is not duplicated or overwritten");
   var craftDagger=craftItems.Single(d=>d.ID.Equals(fx.Dagger.ID));
   Require(craftDagger.Quantity==0&&craftDagger.ShowCost&&craftDagger.ResourceCost!=null,"out-of-stock crafting item supplemented with Quantity=0, ShowCost=true, and ResourceCost");
   Require(fx.CraftService.GetCraftableItems(fx.CreatingGeminate,true).Count==1,"character creation crafting does not supplement out-of-stock items");

   // Shop tooltip: roster-held item shows borrow hint even when in stock (2B) and when out of stock
   var inStockBootsDto=new ItemDataDTO{ID=fx.Boots.ID,NameLocalized="疾行靴",Quantity=1,MaxQuantity=2};
   var inStockTip=fx.ShopView.ShopTooltipParams(inStockBootsDto);
   Require(inStockTip.Data.Hints.Length==2&&inStockTip.Data.Hints[1].IsAction&&inStockTip.Data.Hints[1].Text=="<sprite name=RightKey> 借用","in-stock shop item held by roster shows borrow hint");

   // Shop tooltip: out-of-stock item held only by active party shows "队伍中已用完" non-action hint (1B)
   var usedUpShieldDto=new ItemDataDTO{ID=fx.Shield.ID,NameLocalized="鸢盾",Quantity=0,MaxQuantity=2};
   var usedUpTip=fx.ShopView.ShopTooltipParams(usedUpShieldDto);
   Require(usedUpTip.Data.Hints.Length==2&&!usedUpTip.Data.Hints[1].IsAction&&usedUpTip.Data.Hints[1].Text=="队伍中已用完（持有者：Bram）","out-of-stock item held only by party shows used-up hint");

   // In-stock item held only by active party shows neither borrow nor used-up hint
   var inStockShieldDto=new ItemDataDTO{ID=fx.Shield.ID,NameLocalized="鸢盾",Quantity=1,MaxQuantity=2};
   Require(fx.ShopView.ShopTooltipParams(inStockShieldDto).Data.Hints.Length==1,"in-stock item held only by party shows no extra hint");

   // Shop right-click binds once and borrows from roster character (including equipped item), showing success toast
   fx.ShopView.OnShow();
   fx.ShopView.OnShow();
   Require(fx.ShopView._shopElementInteractions.OnRightClick!=null&&fx.ShopView._shopElementInteractions.OnRightClick.GetInvocationList().Length==1,"shop catalog right-click bound once");
   fx.ShopView._shopElementInteractions.OnRightClick(new UIOutpostItemElement{ItemID=fx.Boots.ID,ItemData=shopBoots,IsEmpty=false});
   Require(fx.View.PushedModals.Count==1,"shop right-click on roster-held item opens borrow modal");
   var borrowModal=(GenericListModalViewState)fx.View.PushedModals[0];
   Require(borrowModal.Title=="借取装备"&&borrowModal.ConfirmButton=="借取","borrow modal title and confirm localized");
   Require(borrowModal.Items.Count==1&&borrowModal.Items[0].Text.Contains("Cora")&&borrowModal.Items[0].Text.Contains("[待命]")&&borrowModal.Items[0].Text.Contains("[已装备]"),"borrow modal lists only roster holder with equipped tag");
   fx.View.CurrentModalState=null;
   borrowModal.OnResult(borrowModal.Items[0]);
   Require(!fx.RosterDrifter.EquipedItemIDs.Contains(fx.Boots.ID)&&fx.BannerSpear.TuckedItemIDs.Contains(fx.Boots.ID),"confirming borrow transfers equipped item from roster character to selected character");
   Require(fx.View.Modules.ToastNotifications.Messages.Count==1&&fx.View.Modules.ToastNotifications.Messages[0].Contains("Cora")&&fx.View.Modules.ToastNotifications.Messages[0].Contains("Boots of Speed"),"borrow success displays toast with source character and item name");

   // Right-click on out-of-stock item held only by active party does NOT open modal and shows used-up toast
   fx.ShopView._shopElementInteractions.OnRightClick(new UIOutpostItemElement{ItemID=fx.Shield.ID,ItemData=usedUpShieldDto,IsEmpty=false});
   Require(fx.View.PushedModals.Count==1,"out-of-stock party-only item does not open borrow modal");
   Require(fx.View.Modules.ToastNotifications.Messages.Count==2&&fx.View.Modules.ToastNotifications.Messages[1]=="「鸢盾」在队伍中已用完（持有者：Bram）","out-of-stock party-only item shows used-up toast on right-click");

   // Crafting right-click borrows in-stock item from roster character (2B) and shows toast
   fx.CraftView.OnShow();
   fx.CraftView.OnShow();
   Require(fx.CraftView._shopElementInteractions.OnRightClick!=null&&fx.CraftView._shopElementInteractions.OnRightClick.GetInvocationList().Length==1,"crafting catalog right-click bound once");
   var inStockSwordDto=new ItemDataDTO{ID=fx.Sword.ID,NameLocalized="粗糙长矛",Quantity=1,MaxQuantity=2};
   fx.CraftView._shopElementInteractions.OnRightClick(new UIOutpostItemElement{ItemID=fx.Sword.ID,ItemData=inStockSwordDto,IsEmpty=false});
   Require(fx.View.PushedModals.Count==2,"crafting right-click on in-stock roster-held item opens borrow modal");
   var craftBorrowModal=(GenericListModalViewState)fx.View.PushedModals[1];
   fx.View.CurrentModalState=null;
   craftBorrowModal.OnResult(craftBorrowModal.Items[0]);
   Require(!fx.RosterDrifter.TuckedItemIDs.Contains(fx.Sword.ID)&&fx.BannerSpear.TuckedItemIDs.Contains(fx.Sword.ID),"crafting borrow transfers item from roster character");
   Require(fx.View.Modules.ToastNotifications.Messages.Count==3&&fx.View.Modules.ToastNotifications.Messages[2]=="已从 Cora 借取「粗糙长矛」","crafting borrow success shows zh-CN toast");

   // Alchemist tooltip + FHButton.onRightClick wiring borrows potion from roster character
   fx.AlchemistView.OnShow();
   fx.AlchemistView.OnShow();
   Require(fx.AlchemistView._alchemistInventoryElementInteractions.OnRightClick!=null&&fx.AlchemistView._alchemistInventoryElementInteractions.OnRightClick.GetInvocationList().Length==1,"alchemist right-click bound once");
   var potionRecipe=new BrewableRecipeDTO{
    ID=fx.Potion.ID,
    Potion=new ItemDataDTO{ID=fx.Potion.ID,NameLocalized="治疗药水",Quantity=0,MaxQuantity=2},
    RemainingCrafts=0,
    Hidden=false
   };
   var hiddenRecipe=new BrewableRecipeDTO{ID=fx.Potion.ID,Potion=potionRecipe.Potion,RemainingCrafts=0,Hidden=true};
   var alchHints=fx.AlchemistView.RecipeTooltipHints(potionRecipe);
   Require(alchHints.Length==2&&alchHints[1].IsAction&&alchHints[1].Text=="<sprite name=RightKey> 借用","alchemist recipe tooltip appends borrow hint");
   Require(fx.AlchemistView.RecipeTooltipHints(hiddenRecipe).Length==1,"hidden alchemist recipe omits borrow hint");

   var alchEl=new UIAlchemistInventoryElement();
   alchEl.Init(new UIAlchemistInventoryElement.Params{RecipeDto=potionRecipe,ElementInteractions=fx.AlchemistView._alchemistInventoryElementInteractions});
   alchEl.Init(new UIAlchemistInventoryElement.Params{RecipeDto=potionRecipe,ElementInteractions=fx.AlchemistView._alchemistInventoryElementInteractions});
   Require(alchEl.m_Button.onRightClick.Listeners.Count==1,"pooled alchemist element binds FHButton.onRightClick only once");
   alchEl.m_Button.onRightClick.Invoke();
   Require(fx.View.PushedModals.Count==3,"alchemist FHButton.onRightClick opens borrow modal");
   var alchBorrowModal=(GenericListModalViewState)fx.View.PushedModals[2];
   fx.View.CurrentModalState=null;
   alchBorrowModal.OnResult(alchBorrowModal.Items[0]);
   Require(!fx.RosterDrifter.TuckedItemIDs.Contains(fx.Potion.ID)&&fx.BannerSpear.TuckedItemIDs.Contains(fx.Potion.ID),"alchemist borrow transfers potion from roster character");
   Require(fx.View.Modules.ToastNotifications.Messages.Count==4&&fx.View.Modules.ToastNotifications.Messages[3]=="已从 Cora 借取「治疗药水」","alchemist borrow success shows zh-CN toast");

   // Right-click on out-of-stock item already owned by selected character shows already-owned toast
   fx.ShopView._shopElementInteractions.OnRightClick(new UIOutpostItemElement{
    ItemID=fx.Boots.ID,
    ItemData=new ItemDataDTO{ID=fx.Boots.ID,NameLocalized="疾行靴",Quantity=0,MaxQuantity=2},
    IsEmpty=false
   });
   Require(fx.View.PushedModals.Count==3,"already-owned out-of-stock item does not open borrow modal");
   Require(fx.View.Modules.ToastNotifications.Messages.Count==5&&fx.View.Modules.ToastNotifications.Messages[4]=="Ayla 已拥有「疾行靴」","already-owned out-of-stock item shows toast");
  }

  // 6. Stock commands pass through and localization resolution works
  {
   var fx=new Fixture();
   fx.MpController.ExecuteCommand(new MultiplayerCommand{Name="Campaign.Character.EquipItem",PlayerID=fx.HostId});
   Require(fx.MpController.ExecutedStockCommands.Count==1&&fx.MpController.ExecutedStockCommands[0]=="Campaign.Character.EquipItem","unrelated commands pass through to stock handler");
   Require(LanItemTransfer.ResolveLanguage("zh-CN")=="zh-CN","resolves zh-CN");
   Require(LanItemTransfer.ResolveLanguage("zh-Hant")=="zh-TW","resolves zh-Hant to zh-TW");
   Require(LanItemTransfer.ResolveLanguage("zh-HK")=="zh-TW","resolves zh-HK to zh-TW");
   Require(LanItemTransfer.ResolveLanguage("ja-JP")=="ja","resolves ja-JP to ja");
   Require(LanItemTransfer.ResolveLanguage("sv-SE")=="en","falls back unknown locale to en");
  }

  // 7. Disabling & UnpatchAll restore stock behavior; incompatible assembly degrades gracefully
  {
   enabled=false;
   var fx=new Fixture();
   fx.BannerSpear.TuckedItemIDs.Add(fx.Boots.ID);
   var disabledTip=fx.EquipView.InventoryTooltipParams(new ItemDataDTO{ID=fx.Boots.ID,NameLocalized="疾行靴"});
   Require(disabledTip.Data.Hints.Length==1,"disabled feature omits tooltip hint");
   fx.Transfer(fx.BannerSpear.ID,fx.Blinkblade.ID,fx.Boots.ID);
   Require(fx.MpController.ExecutedStockCommands.Contains(LanItemTransfer.TransferItemCommand),"disabled feature falls through to stock command handler");

   enabled=true;
   harmony.UnpatchAll(harmony.Id);
   var unpatchedTip=fx.EquipView.InventoryTooltipParams(new ItemDataDTO{ID=fx.Boots.ID,NameLocalized="疾行靴"});
   Require(unpatchedTip.Data.Hints.Length==1,"UnpatchAll restores stock tooltips");

   var badDiagnostics=new List<string>();
   LanItemTransfer.Install(harmony,typeof(string).Assembly,()=>true,badDiagnostics.Add);
   Require(badDiagnostics.Count==1&&badDiagnostics[0].Contains("Character item transfer unavailable"),"incompatible assembly records diagnostic instead of throwing");
  }
 }
}
