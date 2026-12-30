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

public class Item {
 public uint Quantity=1;
 public bool CanBePurchased { get; set; }
 public bool CanBeCrafted { get; set; }
 public bool CanBeBrewed { get; set; }
 public bool Allowed=true;
 public Item(){CanBePurchased=true;}
}

public class Hero {
 public int Gold=30;
 public List<Item> Owned=new List<Item>();
}

public class Campaign {
 public Trading TradingController { get; set; }
 public Characters CharacterController { get; set; }
 public List<Item> Stock=new List<Item>();
 public List<Hero> Heroes=new List<Hero>();
 public IEnumerable<Item> PurchasableItems { get { return Stock; } }
 public IEnumerable<Item> AllItems { get { return Stock.Concat(Heroes.SelectMany(h=>h.Owned)); } }
}

public class Characters {
 public Campaign State;
 [MethodImpl(MethodImplOptions.NoInlining)]
 public void Action_GainItem(Hero hero,Item item,string source){
  if(hero.Owned.Contains(item)||State.Heroes.Count(h=>h.Owned.Contains(item))>=item.Quantity)return;
  hero.Owned.Add(item);
  State.Stock.Remove(item);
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
  harmony.UnpatchAll(harmony.Id);
 }
}
