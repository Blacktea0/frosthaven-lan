using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using FrosthavenLan;
using HarmonyLib;

namespace FHGUI {
 public class FHMapView {
  public Campaign GameController { get; set; }
  public Hero SelectedCharacter { get; set; }
 }
}

public struct Recipe { public Item Item; }
public class Item {
 public int ID;
 public uint Quantity=1;
 public bool IsUnlimitedQuantity { get {return Quantity==0;} }
 public bool CanBePurchased { get; set; }
 public bool CanBeCrafted { get; set; }
 public bool CanBeBrewed { get; set; }
 public bool Allowed=true;
 public Item(){CanBePurchased=true;}
}

public class Hero {
 public int Resources;
 public int Gold=30;
 public List<Item> Owned=new List<Item>();
}

public class Campaign {
 public Trading TradingController { get; set; }
 public Crafting CraftingController { get; set; }
 public List<int> CraftableItemIDs=new List<int>();
 public List<Item> Recipes=new List<Item>();
 public IEnumerable<Item> CraftableItems { get {return Recipes;} }
 public Characters CharacterController { get; set; }
 public List<Item> Stock=new List<Item>();
 public List<Hero> Heroes=new List<Hero>();
 public IEnumerable<Item> PurchasableItems { get { return Stock; } }
 public IEnumerable<Item> AllItems { get { return Stock.Concat(Recipes).Concat(Heroes.SelectMany(h=>h.Owned)); } }
 public int CountItemInstances(Item item){return AllItems.Count(i=>i==item);}
}

public class Characters {
 public Campaign State;
 public Campaign CampaignController { get {return State;} }
 public int Updates;
 [MethodImpl(MethodImplOptions.NoInlining)]
 public void Action_RemoveItem(Hero hero,Item item,string source){
  if(!hero.Owned.Remove(item))return;
  if(!item.IsUnlimitedQuantity){
   if(State.CountItemInstances(item)>=item.Quantity)throw new InvalidOperationException();
   (item.CanBeCrafted?State.Recipes:State.Stock).Add(item);
  }
  Updates++;
 }
 [MethodImpl(MethodImplOptions.NoInlining)]
 public void Action_GainItem(Hero hero,Item item,string source){
  if(hero.Owned.Contains(item)||State.Heroes.Count(h=>h.Owned.Contains(item))>=item.Quantity)return;
  hero.Owned.Add(item);
  (item.CanBeCrafted?State.Recipes:State.Stock).Remove(item);
 }
}

public class Crafting {
 public Item Potion;
 public bool Known;
 public bool IsPotionDiscovered(Item item){return Known&&item==Potion;}
 [MethodImpl(MethodImplOptions.NoInlining)]
 public int GetRecipieRemainingItems(Recipe recipe){return State.CraftableItemIDs.Count(id=>id==recipe.Item.ID);}
 [MethodImpl(MethodImplOptions.NoInlining|MethodImplOptions.NoOptimization)]
 public bool CanBrew(Hero hero,int herbs,bool unlocked){
  var item=Potion;
  return unlocked&&herbs>=2&&!hero.Owned.Contains(item)&&IsPotionDiscovered(item)&&State.CraftableItemIDs.Contains(item.ID);
 }
 public bool Brew(Hero hero,ref int herbs){
  if(!CanBrew(hero,herbs,true))return false;
  State.CharacterController.Action_GainItem(hero,Potion,"alchemy");
  herbs-=2;
  State.CraftableItemIDs.Remove(Potion.ID);
  return hero.Owned.Contains(Potion);
 }
 public Campaign State { get; set; }
 public IEnumerable<Item> CraftableItems {
  [MethodImpl(MethodImplOptions.NoInlining)]
  get {return State.CraftableItems.Where(i=>i.Allowed);}
 }
 public bool Craft(Hero hero,Item item,bool hasIngredients){
  if(!CraftableItems.Contains(item)||hero.Owned.Contains(item)||!hasIngredients)return false;
  State.CharacterController.Action_GainItem(hero,item,"craftsman");
  return hero.Owned.Contains(item);
 }
}

public class Trading {
 public Campaign State { get; set; }
 public Campaign Outpost { get {return State;} }
 public int Remaining=5;
 [MethodImpl(MethodImplOptions.NoInlining)]
 public IEnumerable<Item> ValidBuyableItems(){
  return Outpost.PurchasableItems.Where(i=>i.Allowed);
 }
 public bool Buy(Hero hero,Item item){
  if(!ValidBuyableItems().Contains(item)||hero.Owned.Contains(item)||hero.Gold<15||Remaining==0)return false;
  hero.Gold-=15;
  Remaining--;
  State.CharacterController.Action_GainItem(hero,item,"merchant");
  return hero.Owned.Contains(item);
 }
}

class LanMerchantStockTests {
 static void Check(bool ok,string label){
  if(!ok)throw new Exception(label);
  Console.WriteLine("PASS: "+label);
 }
 static void Main(){
  bool enabled=true;
  var harmony=new Harmony("test.frosthaven.lan.merchant");
  LanMerchantStock.Install(harmony,typeof(FHGUI.FHMapView).Assembly,()=>enabled,
   message=>{throw new Exception(message);});
  var state=new Campaign();
  var shop=state.TradingController=new Trading{State=state};
  var grants=state.CharacterController=new Characters{State=state};
  var first=new Hero();
  var second=new Hero();
  var third=new Hero();
  state.Heroes.AddRange(new[]{first,second,third});
  var boots=new Item();
  state.Stock.Add(boots);
  Check(shop.Buy(first,boots)&&first.Gold==15&&state.Stock.Count==0,"normal price and real stock consumption");
  Check(!shop.Buy(first,boots)&&first.Gold==15&&shop.Remaining==4,"no duplicate purchase or charge");
  Check(shop.Buy(second,boots)&&second.Gold==15,"another hero can buy sold-out equipment");
  Check(shop.ValidBuyableItems().Single()==boots&&boots.Quantity==1,"one virtual entry without editing item data");
  grants.Action_GainItem(third,boots,"reward");
  Check(!third.Owned.Contains(boots),"non-merchant grants retain quantity cap");
  Check(!shop.Buy(third,new Item()),"locked item absent");
  first.Owned.AddRange(new[]{new Item{CanBeCrafted=true},new Item{CanBeBrewed=true},
   new Item{Allowed=false},new Item{CanBePurchased=false},new Item{Quantity=2}});
  Check(shop.ValidBuyableItems().Single()==boots,"preserve campaign filters and exclude non-shop items");
  third.Gold=14;
  Check(!shop.Buy(third,boots)&&third.Gold==14,"insufficient gold");
  third.Gold=30;
  shop.Remaining=0;
  Check(!shop.Buy(third,boots)&&third.Gold==30,"trading allowance exhausted");
  enabled=false;
  Check(!shop.ValidBuyableItems().Any(),"disabled launcher uses original stock");
  grants.Action_GainItem(third,boots,"merchant");
  Check(!third.Owned.Contains(boots),"disabled launcher retains original grant limit");
  Check(!LanMerchantStock.SkipReturn(false,grants,boots),"disabled launcher retains return checks");
  enabled=true;
  grants.Action_RemoveItem(first,boots,"sell");
  Check(!first.Owned.Contains(boots)&&second.Owned.Contains(boots)&&state.Stock.Count==0&&
   grants.Updates==1&&shop.ValidBuyableItems().Contains(boots),"selling surplus leaves virtual stock and updates quests");
  grants.Action_RemoveItem(second,boots,"sell");
  Check(state.Stock.Single()==boots&&grants.Updates==2,"last sale returns one real copy");
  shop.Remaining=1;
  Check(shop.Buy(third,boots)&&state.Stock.Count==0,"buy again after both sales");
  var limited=new Item{Quantity=2};
  foreach(var hero in state.Heroes)hero.Owned.Add(limited);
  grants.Action_RemoveItem(third,limited,"retire");
  Check(!state.Stock.Contains(limited),"retirement discards only surplus");
  grants.Action_RemoveItem(second,limited,"sell");
  Check(state.Stock.Single()==limited,"normal returns resume below quantity two");
  limited.CanBeBrewed=true;
  Check(LanMerchantStock.SkipReturn(false,grants,limited),"surplus potions do not overflow");
  Check(LanMerchantStock.SkipReturn(true,grants,boots),"native unlimited path preserved");
  var fourth=new Hero();
  state.Heroes.Add(fourth);
  var workshop=state.CraftingController=new Crafting{State=state};
  var sword=new Item{Quantity=2,CanBeCrafted=true,CanBePurchased=false};
  state.Recipes.AddRange(new[]{sword,sword});
  Check(workshop.Craft(first,sword,true)&&workshop.Craft(second,sword,true)&&state.Recipes.Count==0,
   "two heroes exhaust the real sword stock");
  Check(!shop.ValidBuyableItems().Contains(sword)&&workshop.CraftableItems.Contains(sword)&&
   !workshop.Craft(third,sword,false),"sold-out sword stays in workshop with ingredients required");
  Check(workshop.Craft(third,sword,true)&&workshop.Craft(fourth,sword,true)&&!workshop.Craft(first,sword,true),
   "third and fourth heroes can craft one sword each");
  grants.Action_RemoveItem(first,sword,"sell");
  Check(!first.Owned.Contains(sword)&&state.Recipes.Count==0&&workshop.Craft(first,sword,true),
   "sell and reacquire with three other owners");
  foreach(var hero in state.Heroes)grants.Action_RemoveItem(hero,sword,"sell");
  Check(state.Recipes.Count==2&&state.Heroes.All(h=>!h.Owned.Contains(sword)),"all sales restore only original stock");
  var ring=new Item{Quantity=2};
  state.Stock.AddRange(new[]{ring,ring});
  shop.Remaining=5;
  foreach(var hero in state.Heroes)hero.Gold=30;
  Check(state.Heroes.All(h=>shop.Buy(h,ring)&&h.Gold==15),"four paid purchases from stock of two");
  grants.Action_RemoveItem(first,ring,"sell");
  Check(shop.Buy(first,ring)&&first.Gold==0&&shop.Remaining==0,"paid repurchase after surplus sale");
  var potion=workshop.Potion=new Item{ID=11,Quantity=2,CanBeBrewed=true,CanBePurchased=false};
  var recipe=new Recipe{Item=potion};
  int herbs=10;
  Check(!workshop.Brew(first,ref herbs)&&workshop.GetRecipieRemainingItems(recipe)==0,"undiscovered potion stays locked");
  workshop.Known=true;
  state.CraftableItemIDs.AddRange(new[]{11,11});
  Check(workshop.Brew(first,ref herbs)&&workshop.Brew(second,ref herbs)&&state.CraftableItemIDs.Count==0,"two real potions");
  enabled=false;
  Check(!workshop.Brew(third,ref herbs)&&workshop.GetRecipieRemainingItems(recipe)==0,"native stock when disabled");
  enabled=true;
  Check(workshop.GetRecipieRemainingItems(recipe)==1&&!workshop.CanBrew(third,1,true)&&!workshop.CanBrew(third,2,false),"restock preserves ingredients and unlocks");
  Check(workshop.Brew(third,ref herbs)&&workshop.Brew(fourth,ref herbs)&&!workshop.Brew(first,ref herbs)&&herbs==2,"one potion per hero and four payments");
  grants.Action_RemoveItem(third,potion,"sell");
  Check(workshop.Brew(third,ref herbs)&&herbs==0&&!state.Stock.Contains(potion),"sell surplus and brew again");
  harmony.UnpatchAll(harmony.Id);
 }
}
