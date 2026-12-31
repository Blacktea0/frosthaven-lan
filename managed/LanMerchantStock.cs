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
  static MethodInfo unlimited,campaignController,countInstances;
  static MethodInfo craftable,craftState;

  internal static void Install(Harmony harmony,Assembly game,Func<bool> isEnabled,Action<string> diagnostic){
   enabled=null;
   try {
    var controller=AccessTools.PropertyGetter(game.GetType("FHGUI.FHMapView",true),"GameController").ReturnType;
    var trading=AccessTools.PropertyGetter(controller,"TradingController").ReturnType;
    var crafting=AccessTools.PropertyGetter(controller,"CraftingController").ReturnType;
    var recipes=AccessTools.PropertyGetter(crafting,"CraftableItems");
    craftState=AccessTools.PropertyGetter(crafting,"State");
    var characters=AccessTools.PropertyGetter(controller,"CharacterController").ReturnType;
    var valid=AccessTools.DeclaredMethod(trading,"ValidBuyableItems",Type.EmptyTypes);
    var item=valid.ReturnType.GetGenericArguments()[0];
    if(valid.ReturnType!=typeof(IEnumerable<>).MakeGenericType(item)||!item.IsClass)
     throw new NotSupportedException("Unexpected merchant catalog type");
    state=AccessTools.PropertyGetter(trading,"State");
    allItems=AccessTools.PropertyGetter(state.ReturnType,"AllItems");
    purchasable=AccessTools.PropertyGetter(AccessTools.PropertyGetter(trading,"Outpost").ReturnType,"PurchasableItems");
    craftable=AccessTools.PropertyGetter(purchasable.DeclaringType,"CraftableItems");
    if(craftState.ReturnType!=state.ReturnType||craftable.ReturnType!=valid.ReturnType||recipes.ReturnType!=valid.ReturnType)
     throw new NotSupportedException("Unexpected crafting catalog type");
    canBuy=AccessTools.PropertyGetter(item,"CanBePurchased");
    craft=AccessTools.PropertyGetter(item,"CanBeCrafted");
    brew=AccessTools.PropertyGetter(item,"CanBeBrewed");
    quantity=AccessTools.Field(item,"Quantity");
    var character=AccessTools.PropertyGetter(game.GetType("FHGUI.FHMapView"),"SelectedCharacter").ReturnType;
    var gain=AccessTools.DeclaredMethod(characters,"Action_GainItem",new[]{character,item,typeof(string)});
    var remove=AccessTools.DeclaredMethod(characters,"Action_RemoveItem",new[]{character,item,typeof(string)});
    unlimited=AccessTools.PropertyGetter(item,"IsUnlimitedQuantity");
    campaignController=AccessTools.PropertyGetter(characters,"CampaignController");
    countInstances=AccessTools.Method(campaignController.ReturnType,"CountItemInstances",new[]{item});
    if(remove==null||remove.IsStatic||unlimited.ReturnType!=typeof(bool)||countInstances.ReturnType!=typeof(int))
     throw new NotSupportedException("Unexpected merchant return contract");
    if(gain==null||gain.IsStatic||quantity.FieldType!=typeof(uint)||allItems.ReturnType!=valid.ReturnType||
       purchasable.ReturnType!=valid.ReturnType||canBuy.ReturnType!=typeof(bool)||
       craft.ReturnType!=typeof(bool)||brew.ReturnType!=typeof(bool))
     throw new NotSupportedException("Unexpected merchant stock contract");
    harmony.Patch(remove,transpiler:new HarmonyMethod(typeof(LanMerchantStock),"MerchantReturn"));
    harmony.Patch(gain,transpiler:new HarmonyMethod(typeof(LanMerchantStock),"MerchantLimit"));
    harmony.Patch(valid,transpiler:new HarmonyMethod(typeof(LanMerchantStock),"MerchantCatalog"));
    harmony.Patch(recipes,transpiler:new HarmonyMethod(typeof(LanMerchantStock),"MerchantCatalog"));
    enabled=isEnabled;
   } catch(Exception error){
    diagnostic("Unlimited merchant stock unavailable; keeping original quantities: "+error);
   }
  }

  static bool ShopItem(object item,bool? crafting){
   if((uint)quantity.GetValue(item)==0||(bool)brew.Invoke(item,null))return false;
   bool recipe=(bool)craft.Invoke(item,null);
   return (!crafting.HasValue||crafting.Value==recipe)&&(recipe||(bool)canBuy.Invoke(item,null));
  }

  // Removal has already detached the item. If the pool is still full, use
  // the native no-return path so quests and equipment checks still run.
  public static bool SkipReturn(bool original,object characters,object item){
   if(original||enabled==null||!enabled()||!ShopItem(item,null))return original;
   var campaign=campaignController.Invoke(characters,null);
   return (int)countInstances.Invoke(campaign,new[]{item})>=(uint)quantity.GetValue(item);
  }

  public static IEnumerable<CodeInstruction> MerchantReturn(IEnumerable<CodeInstruction> instructions){
   int matches=0;
   foreach(var op in instructions){
    yield return op;
    if(op.Calls(unlimited)){
     matches++;
     yield return new CodeInstruction(OpCodes.Ldarg_0);
     yield return new CodeInstruction(OpCodes.Ldarg_2);
     yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(LanMerchantStock),"SkipReturn"));
    }
   }
   if(matches!=1)throw new NotSupportedException("Expected one item return check");
  }

  // Only change the comparison for a shop grant. The original CanHaveItem,
  // payment, stock removal, quest and event paths still run.
  public static uint PurchaseLimit(uint limit,string source,object item){
   return (source=="merchant"||source=="craftsman")&&enabled!=null&&enabled()&&
    ShopItem(item,source=="craftsman")?uint.MaxValue:limit;
  }

  public static IEnumerable<CodeInstruction> MerchantLimit(IEnumerable<CodeInstruction> instructions){
   int matches=0;
   foreach(var op in instructions){
    yield return op;
    if(op.opcode==OpCodes.Ldfld&&Equals(op.operand,quantity)){
     matches++;
     yield return new CodeInstruction(OpCodes.Ldarg_3);
     yield return new CodeInstruction(OpCodes.Ldarg_2);
     yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(LanMerchantStock),"PurchaseLimit"));
    }
   }
   if(matches!=1)throw new NotSupportedException("Expected one item quantity check");
  }

  // A sold-out shop has no remaining ID in its stock list. Restore a
  // virtual copy from campaign holdings, never from the global definition list.
  // Run this before the game's own validity and merchant-specific filters.
  public static IEnumerable<T> Restock<T>(IEnumerable<T> stock,object controller,bool crafting) where T:class {
   if(enabled==null||!enabled())return stock;
   var result=new List<T>(stock);
   var available=new HashSet<T>(result);
   var counts=new Dictionary<T,uint>();
   var campaign=(crafting?craftState:state).Invoke(controller,null);
   foreach(var item in (IEnumerable<T>)allItems.Invoke(campaign,null)){
    if(item==null||available.Contains(item))continue;
    if(!ShopItem(item,crafting))continue;
    uint limit=(uint)quantity.GetValue(item);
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
    if(op.Calls(purchasable)||op.Calls(craftable)){
     matches++;
     yield return new CodeInstruction(OpCodes.Ldarg_0);
     yield return new CodeInstruction(op.Calls(craftable)?OpCodes.Ldc_I4_1:OpCodes.Ldc_I4_0);
     yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(LanMerchantStock),"Restock")
      .MakeGenericMethod(quantity.DeclaringType));
    }
   }
   if(matches!=1)throw new NotSupportedException("Expected one merchant stock read");
  }
 }
}
