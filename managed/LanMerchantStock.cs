using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace FrosthavenLan {
 public static class LanMerchantStock {
  static Func<bool> enabled;
  static MethodInfo state,allItems,purchasable,canBuy,craft,brew;
  static FieldInfo quantity;

  internal static void Install(Harmony harmony,Assembly game,Func<bool> isEnabled,Action<string> diagnostic){
   enabled=null;
   try {
    var controller=AccessTools.PropertyGetter(game.GetType("FHGUI.FHMapView",true),"GameController").ReturnType;
    var trading=AccessTools.PropertyGetter(controller,"TradingController").ReturnType;
    var characters=AccessTools.PropertyGetter(controller,"CharacterController").ReturnType;
    var valid=AccessTools.DeclaredMethod(trading,"ValidBuyableItems",Type.EmptyTypes);
    var item=valid.ReturnType.GetGenericArguments()[0];
    if(valid.ReturnType!=typeof(IEnumerable<>).MakeGenericType(item)||!item.IsClass)
     throw new NotSupportedException("Unexpected merchant catalog type");
    state=AccessTools.PropertyGetter(trading,"State");
    allItems=AccessTools.PropertyGetter(state.ReturnType,"AllItems");
    purchasable=AccessTools.PropertyGetter(AccessTools.PropertyGetter(trading,"Outpost").ReturnType,"PurchasableItems");
    canBuy=AccessTools.PropertyGetter(item,"CanBePurchased");
    craft=AccessTools.PropertyGetter(item,"CanBeCrafted");
    brew=AccessTools.PropertyGetter(item,"CanBeBrewed");
    quantity=AccessTools.Field(item,"Quantity");
    var character=AccessTools.PropertyGetter(game.GetType("FHGUI.FHMapView"),"SelectedCharacter").ReturnType;
    var gain=AccessTools.DeclaredMethod(characters,"Action_GainItem",new[]{character,item,typeof(string)});
    if(gain==null||gain.IsStatic||quantity.FieldType!=typeof(uint)||allItems.ReturnType!=valid.ReturnType||
       purchasable.ReturnType!=valid.ReturnType||canBuy.ReturnType!=typeof(bool)||
       craft.ReturnType!=typeof(bool)||brew.ReturnType!=typeof(bool))
     throw new NotSupportedException("Unexpected merchant stock contract");
    harmony.Patch(gain,transpiler:new HarmonyMethod(typeof(LanMerchantStock),"MerchantLimit"));
    harmony.Patch(valid,transpiler:new HarmonyMethod(typeof(LanMerchantStock),"MerchantCatalog"));
    enabled=isEnabled;
   } catch(Exception error){
    diagnostic("Unlimited merchant stock unavailable; keeping original quantities: "+error);
   }
  }

  // Only change the comparison for a merchant grant. The original CanHaveItem,
  // payment, stock removal, quest and event paths still run.
  public static uint PurchaseLimit(uint limit,string source){
   return source=="merchant"&&enabled!=null&&enabled()?uint.MaxValue:limit;
  }

  public static IEnumerable<CodeInstruction> MerchantLimit(IEnumerable<CodeInstruction> instructions){
   int matches=0;
   foreach(var op in instructions){
    yield return op;
    if(op.opcode==OpCodes.Ldfld&&Equals(op.operand,quantity)){
     matches++;
     yield return new CodeInstruction(OpCodes.Ldarg_3);
     yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(LanMerchantStock),"PurchaseLimit"));
    }
   }
   if(matches!=1)throw new NotSupportedException("Expected one item quantity check");
  }

  // A sold-out shop has no remaining ID in PurchasableItemIDs. Restore a
  // virtual copy from campaign holdings, never from the global definition list.
  // Run this before the game's own validity and merchant-specific filters.
  public static IEnumerable<T> Restock<T>(IEnumerable<T> stock,object trading) where T:class {
   if(enabled==null||!enabled())return stock;
   var result=new List<T>(stock);
   var available=new HashSet<T>(result);
   var counts=new Dictionary<T,uint>();
   var campaign=state.Invoke(trading,null);
   foreach(var item in (IEnumerable<T>)allItems.Invoke(campaign,null)){
    if(item==null||available.Contains(item))continue;
    uint limit=(uint)quantity.GetValue(item);
    if(limit==0||!(bool)canBuy.Invoke(item,null)||(bool)craft.Invoke(item,null)||(bool)brew.Invoke(item,null))continue;
    uint count;
    counts.TryGetValue(item,out count);
    counts[item]=++count;
    if(count>=limit&&available.Add(item))result.Add(item);
   }
   return result;
  }

  public static IEnumerable<CodeInstruction> MerchantCatalog(IEnumerable<CodeInstruction> instructions){
   int matches=0;
   foreach(var op in instructions){
    yield return op;
    if(op.Calls(purchasable)){
     matches++;
     yield return new CodeInstruction(OpCodes.Ldarg_0);
     yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(LanMerchantStock),"Restock")
      .MakeGenericMethod(quantity.DeclaringType));
    }
   }
   if(matches!=1)throw new NotSupportedException("Expected one merchant stock read");
  }
 }
}
