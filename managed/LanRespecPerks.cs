using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace FrosthavenLan {
 public static class LanRespecPerks {
  static Contract active;

  sealed class Contract {
   internal readonly MethodInfo Respec, UnlearnCards, HasCardsToRespec, AddPerkMarks;
   internal readonly MethodInfo MaxOneHandSlots, UnequipItem, EnsureSmallItemLimit;
   internal readonly MethodInfo PerksGetter, EquippedItemsGetter;
   internal readonly FieldInfo PerkIDs, PerkCost, ItemType;
   internal readonly int OneHandWeaponType, TwoHandWeaponType;
   internal readonly Func<bool> IsEnabled;
   internal readonly Action<string> Diagnostic;

   internal Contract(Assembly game,Func<bool> isEnabled,Action<string> diagnostic){
    IsEnabled=isEnabled;
    Diagnostic=diagnostic;
    var controller=ResolveController(game);
    Respec=RequireRespec(controller);
    UnlearnCards=RequireMethod(controller,"Action_UnlearnCards",1,typeof(void));
    var characterType=UnlearnCards.GetParameters()[0].ParameterType;
    HasCardsToRespec=RequireExactMethod(controller,"GetCharacterHasCardsToRespec",typeof(bool),characterType);
    AddPerkMarks=RequireExactMethod(controller,"Action_AddPerkMarks",typeof(void),characterType,typeof(int));
    MaxOneHandSlots=RequireExactMethod(controller,"GetMaxOneHandSlots",typeof(uint),characterType);
    EnsureSmallItemLimit=RequireExactMethod(controller,"Action_EnsureSmallItemLimit",typeof(void),characterType);
    UnequipItem=RequireMethod(controller,"Action_UnequipItem",2,typeof(void));
    var unequipParams=UnequipItem.GetParameters();
    if(unequipParams[0].ParameterType!=characterType)
     throw new NotSupportedException("Unsupported Action_UnequipItem signature");
    var itemType=unequipParams[1].ParameterType;

    VerifyRespecFlow(Respec,UnlearnCards);

    PerkIDs=RequireField(characterType,"PerkIDs");
    if(!typeof(IList).IsAssignableFrom(PerkIDs.FieldType))
     throw new NotSupportedException("Unsupported CharacterState.PerkIDs type: "+PerkIDs.FieldType.FullName);

    var perksProp=RequireProperty(characterType,"Perks");
    PerksGetter=perksProp.GetGetMethod(true);
    var perkType=ElementType(perksProp.PropertyType);
    if(perkType==null)throw new NotSupportedException("Unsupported CharacterState.Perks type");
    PerkCost=RequireField(perkType,"Cost",typeof(int));

    var equippedProp=RequireProperty(characterType,"EquipedItems");
    EquippedItemsGetter=equippedProp.GetGetMethod(true);
    if(ElementType(equippedProp.PropertyType)!=itemType)
     throw new NotSupportedException("Unsupported CharacterState.EquipedItems type");

    ItemType=RequireField(itemType,"Type");
    if(!ItemType.FieldType.IsEnum)throw new NotSupportedException("Unsupported ItemDef.Type enum");
    OneHandWeaponType=Convert.ToInt32(Enum.Parse(ItemType.FieldType,"OneHandWeapon"));
    TwoHandWeaponType=Convert.ToInt32(Enum.Parse(ItemType.FieldType,"TwoHandWeapon"));
   }
  }

  static Type ResolveController(Assembly game){
   var direct=game.GetType("FHRL.CharacterController",false);
   if(direct!=null)return direct;
   var view=game.GetType("FHGUI.FHMapView",true);
   var gameController=RequireProperty(view,"GameController").PropertyType;
   return RequireProperty(gameController,"CharacterController").PropertyType;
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

  static MethodInfo RequireRespec(Type controller){
   var method=AccessTools.DeclaredMethod(controller,"Respec");
   if(method==null||method.IsStatic||method.GetParameters().Length!=1)
    throw new NotSupportedException("Unsupported CharacterController.Respec signature");
   return method;
  }

  static MethodInfo RequireMethod(Type owner,string name,int parameterCount,Type returnType){
   var method=AccessTools.DeclaredMethod(owner,name);
   if(method==null||method.IsStatic||method.ReturnType!=returnType||method.GetParameters().Length!=parameterCount)
    throw new NotSupportedException("Unsupported instance method: "+owner.FullName+"."+name);
   return method;
  }

  static MethodInfo RequireExactMethod(Type owner,string name,Type returnType,params Type[] parameters){
   var method=AccessTools.DeclaredMethod(owner,name,parameters);
   if(method==null||method.IsStatic||method.ReturnType!=returnType)
    throw new NotSupportedException("Unsupported instance method: "+owner.FullName+"."+name);
   return method;
  }

  static FieldInfo RequireField(Type owner,string name,Type type=null){
   var field=AccessTools.DeclaredField(owner,name);
   if(field==null||field.IsStatic||(type!=null&&field.FieldType!=type))
    throw new NotSupportedException("Unsupported instance field: "+owner.FullName+"."+name);
   return field;
  }

  static PropertyInfo RequireProperty(Type owner,string name){
   var property=AccessTools.Property(owner,name);
   var getter=property==null?null:property.GetGetMethod(true);
   if(getter==null||getter.IsStatic||getter.GetParameters().Length!=0)
    throw new NotSupportedException("Unsupported instance getter: "+owner.FullName+"."+name);
   return property;
  }

  static void VerifyRespecFlow(MethodInfo respec,MethodInfo unlearnCards){
   int begin=-1, unlearn=-1, end=-1;
   var code=PatchDiscovery.Read(respec);
   for(int i=0;i<code.Count;i++){
    var op=code[i].opcode;
    if(op!=OpCodes.Call&&op!=OpCodes.Callvirt)continue;
    var called=code[i].operand as MethodInfo;
    if(called==null)continue;
    if(called.Name=="BeginResult"&&begin<0)begin=i;
    else if(Equals(called,unlearnCards))unlearn=i;
    else if(called.Name=="EndResult")end=i;
   }
   if(begin<0||unlearn<=begin||end<=unlearn)
    throw new NotSupportedException("CharacterController.Respec does not call Action_UnlearnCards inside BeginResult/EndResult");
  }

  internal static void Install(Harmony harmony,Assembly game,Func<bool> isEnabled,Action<string> diagnostic){
   active=null;
   try {
    var contract=new Contract(game,isEnabled,diagnostic);
    active=contract;
    harmony.Patch(contract.UnlearnCards,postfix:new HarmonyMethod(typeof(LanRespecPerks),"AfterUnlearnCards"));
    harmony.Patch(contract.HasCardsToRespec,postfix:new HarmonyMethod(typeof(LanRespecPerks),"AfterHasCardsToRespec"));
   } catch(Exception error){
    active=null;
    diagnostic("Character respec perk reset unavailable; using the original respec behavior: "+error);
   }
  }

  public static void AfterHasCardsToRespec(object __0,ref bool __result){
   if(__result||__0==null)return;
   var contract=active;
   if(contract==null)return;
   try {
    if(!contract.IsEnabled())return;
    var perkIds=contract.PerkIDs.GetValue(__0) as IList;
    if(perkIds!=null&&perkIds.Count>0)__result=true;
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character respec perk check disabled: "+error);
   }
  }

  public static void AfterUnlearnCards(object __instance,object __0){
   var contract=active;
   if(contract==null||__instance==null||__0==null)return;
   try {
    if(!contract.IsEnabled())return;
    var perkIds=contract.PerkIDs.GetValue(__0) as IList;
    if(perkIds==null||perkIds.Count==0)return;

    int refund=0;
    var perks=contract.PerksGetter.Invoke(__0,null) as IEnumerable;
    if(perks!=null){
     foreach(var perk in perks){
      if(perk==null)continue;
      int cost=(int)contract.PerkCost.GetValue(perk);
      if(cost>0)refund=checked(refund+cost);
     }
    }

    perkIds.Clear();
    if(refund>0)contract.AddPerkMarks.Invoke(__instance,new object[]{__0,refund});

    EnforceHandSlotLimit(contract,__instance,__0);
   } catch(Exception error){
    active=null;
    contract.Diagnostic("Character respec perk reset disabled: "+error);
   }
  }

  static void EnforceHandSlotLimit(Contract contract,object controller,object character){
   int maxHandSlots=checked((int)(uint)contract.MaxOneHandSlots.Invoke(controller,new object[]{character})+1);
   var equipped=contract.EquippedItemsGetter.Invoke(character,null) as IEnumerable;
   if(equipped==null)return;
   var oneHandItems=new List<object>();
   int twoHandCount=0;
   foreach(var item in equipped){
    if(item==null)continue;
    int kind=Convert.ToInt32(contract.ItemType.GetValue(item));
    if(kind==contract.OneHandWeaponType)oneHandItems.Add(item);
    else if(kind==contract.TwoHandWeaponType)twoHandCount++;
   }
   int usedHandSlots=oneHandItems.Count+twoHandCount*2;
   bool unequipped=false;
   while(usedHandSlots>maxHandSlots&&oneHandItems.Count>0){
    int last=oneHandItems.Count-1;
    var item=oneHandItems[last];
    oneHandItems.RemoveAt(last);
    contract.UnequipItem.Invoke(controller,new object[]{character,item});
    usedHandSlots--;
    unequipped=true;
   }
   if(unequipped)contract.EnsureSmallItemLimit.Invoke(controller,new object[]{character});
  }
 }
}
