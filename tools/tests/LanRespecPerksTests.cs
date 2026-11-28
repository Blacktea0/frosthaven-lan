using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using FrosthavenLan;
using HarmonyLib;
using FHRL;

namespace FHRL {
 public struct CharacterID {
  public Guid ID;
  public CharacterID(Guid id){ID=id;}
 }
 public struct PerkID {
  public string Value;
  public PerkID(string value){Value=value;}
 }
 public struct ClassCardID {
  public string Value;
  public ClassCardID(string value){Value=value;}
 }
 public struct ItemID {
  public string Value;
  public ItemID(string value){Value=value;}
 }
 [Flags]
 public enum EPerkFlag {
  None=0,
  AddOneAdditionalOneHandSlot=1<<11
 }
 public enum ItemEquipType {
  SmallItem=0,
  Head=1,
  Body=2,
  Feet=3,
  OneHandWeapon=4,
  TwoHandWeapon=5
 }
 public sealed class PerkDef {
  public PerkID ID;
  public int Cost;
  public EPerkFlag Flags;
 }
 public sealed class ClassCardDef {
  public ClassCardID ID;
  public uint Level;
 }
 public sealed class ItemDef {
  public ItemID ID;
  public ItemEquipType Type;
 }
 public sealed class CampaignEvent {
  public sealed class CharacterPerkMarksChanged {
   public uint OldMarks, Marks;
  }
  public sealed class CharacterUnequipItem {
   public ItemDef Item;
  }
 }
 public sealed class CampaignResult {
  public readonly List<object> Events=new List<object>();
  public bool HasEvent<T>(){return Events.Any(e=>e is T);}
 }
 public sealed class CharacterState {
  public CharacterID ID;
  public uint Level=2;
  public uint Gold=100;
  public uint CardUnlocks;
  public uint PerkMarks;
  public readonly List<PerkID> PerkIDs=new List<PerkID>();
  public readonly List<ClassCardID> UnusedCardIDs=new List<ClassCardID>();
  public readonly List<ClassCardID> SelectedCardIDs=new List<ClassCardID>();
  public readonly List<ItemID> EquipedItemIDs=new List<ItemID>();
  public readonly List<ItemID> TuckedItemIDs=new List<ItemID>();
  public readonly Dictionary<PerkID,PerkDef> PerkDefs=new Dictionary<PerkID,PerkDef>();
  public readonly Dictionary<ClassCardID,ClassCardDef> CardDefs=new Dictionary<ClassCardID,ClassCardDef>();
  public readonly Dictionary<ItemID,ItemDef> ItemDefs=new Dictionary<ItemID,ItemDef>();
  public IEnumerable<PerkDef> Perks { get { return PerkIDs.Select(id=>PerkDefs[id]); } }
  public IEnumerable<ClassCardDef> OwnedCards { get { return UnusedCardIDs.Concat(SelectedCardIDs).Select(id=>CardDefs[id]); } }
  public IEnumerable<ItemDef> EquipedItems { get { return EquipedItemIDs.Select(id=>ItemDefs[id]); } }
 }
 public sealed class CampaignController {
  public CharacterController CharacterController { get; set; }
 }
 public class BaseController {
  protected CampaignResult currentResult;
  [MethodImpl(MethodImplOptions.NoInlining)]
  protected void BeginResult(){currentResult=new CampaignResult();}
  [MethodImpl(MethodImplOptions.NoInlining)]
  protected void Notify(object evt){if(currentResult!=null)currentResult.Events.Add(evt);}
  [MethodImpl(MethodImplOptions.NoInlining)]
  protected CampaignResult EndResult(){var r=currentResult;currentResult=null;return r;}
 }
 public sealed class CharacterController:BaseController {
  public readonly List<CharacterState> Characters=new List<CharacterState>();
  public int SmallItemLimitChecks;

  [MethodImpl(MethodImplOptions.NoInlining)]
  public uint GetCostToRespec(CharacterState character){return 10u*character.Level;}

  [MethodImpl(MethodImplOptions.NoInlining)]
  public bool GetCharacterHasCardsToRespec(CharacterState character){
   return character.OwnedCards.Any(card=>card.Level>1);
  }

  [MethodImpl(MethodImplOptions.NoInlining)]
  public bool GetCanRespecCharacter(CharacterState character,bool throwException){
   if(character.Gold<GetCostToRespec(character)){
    if(throwException)throw new InvalidOperationException("Not enough gold");
    return false;
   }
   if(!GetCharacterHasCardsToRespec(character)){
    if(throwException)throw new InvalidOperationException("No cards to respec");
    return false;
   }
   return true;
  }

  [MethodImpl(MethodImplOptions.NoInlining)]
  void Action_TakeGold(CharacterState character,int gold){
   character.Gold=(uint)Math.Max(0,(int)character.Gold-gold);
  }

  [MethodImpl(MethodImplOptions.NoInlining)]
  void Action_UnlearnCards(CharacterState character){
   foreach(var card in character.OwnedCards.Where(c=>c.Level>1).ToList()){
    character.UnusedCardIDs.Remove(card.ID);
    character.SelectedCardIDs.Remove(card.ID);
    character.CardUnlocks++;
   }
  }

  [MethodImpl(MethodImplOptions.NoInlining)]
  void Action_AddPerkMarks(CharacterState character,int perkMarks){
   if(perkMarks==0)return;
   uint oldMarks=character.PerkMarks;
   character.PerkMarks=(uint)Math.Max(0L,(long)character.PerkMarks+perkMarks);
   Notify(new CampaignEvent.CharacterPerkMarksChanged{OldMarks=oldMarks,Marks=character.PerkMarks});
  }

  [MethodImpl(MethodImplOptions.NoInlining)]
  public uint GetMaxOneHandSlots(CharacterState character){
   uint slots=1;
   if(character.Perks.Any(p=>(p.Flags&EPerkFlag.AddOneAdditionalOneHandSlot)!=0))slots++;
   return slots;
  }

  [MethodImpl(MethodImplOptions.NoInlining)]
  void Action_UnequipItem(CharacterState character,ItemDef item){
   character.TuckedItemIDs.Add(item.ID);
   character.EquipedItemIDs.Remove(item.ID);
   Notify(new CampaignEvent.CharacterUnequipItem{Item=item});
  }

  [MethodImpl(MethodImplOptions.NoInlining)]
  void Action_EnsureSmallItemLimit(CharacterState character){
   SmallItemLimitChecks++;
  }

  [MethodImpl(MethodImplOptions.NoInlining)]
  public CampaignResult Respec(CharacterID id){
   var character=Characters.First(c=>c.ID.ID==id.ID);
   GetCanRespecCharacter(character,true);
   BeginResult();
   uint cost=GetCostToRespec(character);
   Action_TakeGold(character,(int)cost);
   Action_UnlearnCards(character);
   return EndResult();
  }
 }
}

namespace FHGUI {
 public sealed class FHMapView {
  public CampaignController GameController { get; set; }
 }
}

class LanRespecPerksTests {
 static void Require(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS: "+label);}

 static CharacterState MakeCharacter(uint level,uint gold,uint unspentMarks){
  var c=new CharacterState{ID=new CharacterID(Guid.NewGuid()),Level=level,Gold=gold,PerkMarks=unspentMarks};
  var card1=new ClassCardDef{ID=new ClassCardID("c1"),Level=1};
  var card2=new ClassCardDef{ID=new ClassCardID("c2"),Level=2};
  var card3=new ClassCardDef{ID=new ClassCardID("c3"),Level=3};
  c.CardDefs[card1.ID]=card1;c.CardDefs[card2.ID]=card2;c.CardDefs[card3.ID]=card3;
  c.SelectedCardIDs.Add(card1.ID);
  var p1=new PerkDef{ID=new PerkID("p1"),Cost=1};
  var p2=new PerkDef{ID=new PerkID("p2"),Cost=2};
  var pHand=new PerkDef{ID=new PerkID("pHand"),Cost=1,Flags=EPerkFlag.AddOneAdditionalOneHandSlot};
  c.PerkDefs[p1.ID]=p1;c.PerkDefs[p2.ID]=p2;c.PerkDefs[pHand.ID]=pHand;
  var h1=new ItemDef{ID=new ItemID("h1"),Type=ItemEquipType.OneHandWeapon};
  var h2=new ItemDef{ID=new ItemID("h2"),Type=ItemEquipType.OneHandWeapon};
  var h3=new ItemDef{ID=new ItemID("h3"),Type=ItemEquipType.OneHandWeapon};
  var twoHand=new ItemDef{ID=new ItemID("th1"),Type=ItemEquipType.TwoHandWeapon};
  c.ItemDefs[h1.ID]=h1;c.ItemDefs[h2.ID]=h2;c.ItemDefs[h3.ID]=h3;c.ItemDefs[twoHand.ID]=twoHand;
  return c;
 }

 static int Main(){
  try {
   var diagnostics=new List<string>();
   bool enabled=true;
   var harmony=new Harmony("frosthaven.tests.respec-perks");
   LanRespecPerks.Install(harmony,typeof(LanRespecPerksTests).Assembly,()=>enabled,diagnostics.Add);
   Require(diagnostics.Count==0,"installs cleanly on a compatible CharacterController");

   var controller=new CharacterController();

   // 1. Respec resets level > 1 cards AND all learned perks (including duplicates and multi-cost perks) and refunds perk marks inside Respec's Result.
   var hero=MakeCharacter(3,100,1);
   hero.SelectedCardIDs.Add(new ClassCardID("c2"));
   hero.UnusedCardIDs.Add(new ClassCardID("c3"));
   hero.PerkIDs.Add(new PerkID("p1"));
   hero.PerkIDs.Add(new PerkID("p1")); // duplicate single-cost perk
   hero.PerkIDs.Add(new PerkID("p2")); // 2-point perk -> total cost = 1 + 1 + 2 = 4
   controller.Characters.Add(hero);

   var result=controller.Respec(hero.ID);
   Require(hero.Gold==70,"respec still charges the original gold cost");
   Require(hero.CardUnlocks==2&&hero.OwnedCards.Count()==1,"respec still unlearns level 2+ cards and refunds card unlocks");
   Require(hero.PerkIDs.Count==0,"respec clears all learned perks");
   Require(hero.PerkMarks==5,"respec refunds the exact sum of learned perk costs including duplicates and multi-mark perks");
   Require(result.HasEvent<CampaignEvent.CharacterPerkMarksChanged>(),"respec emits CharacterPerkMarksChanged inside its result so attack modifier decks recalculate");
   Require(!controller.GetCanRespecCharacter(hero,false),"after respec clears both cards and perks, character cannot immediately respec again");

   // 2. Respec with no learned perks still unlearns cards and does not emit a perk mark event.
   var noPerks=MakeCharacter(2,50,2);
   noPerks.SelectedCardIDs.Add(new ClassCardID("c2"));
   controller.Characters.Add(noPerks);
   var noPerkResult=controller.Respec(noPerks.ID);
   Require(noPerks.CardUnlocks==1&&noPerks.PerkMarks==2,"respec without perks preserves existing perk marks");
   Require(!noPerkResult.HasEvent<CampaignEvent.CharacterPerkMarksChanged>(),"respec without perks avoids spurious perk events");

   // 3. Level 1 character with learned perks (e.g. lineage perks) can pay gold to respec perks even without level 2+ cards.
   var level1=MakeCharacter(1,20,0);
   level1.PerkIDs.Add(new PerkID("p2"));
   controller.Characters.Add(level1);
   Require(controller.GetCanRespecCharacter(level1,false),"character with learned perks can respec even with no level 2+ cards");
   var level1Result=controller.Respec(level1.ID);
   Require(level1.Gold==10&&level1.PerkIDs.Count==0&&level1.PerkMarks==2,"level 1 perk-only respec charges gold, clears perks, and refunds marks");
   Require(level1Result.HasEvent<CampaignEvent.CharacterPerkMarksChanged>(),"perk-only respec emits perk mark change event");
   Require(!controller.GetCanRespecCharacter(level1,false),"perk-only respec disables once perks are cleared");

   // 4. Losing AddOneAdditionalOneHandSlot perk unequips excess one-hand items cleanly (3 one-hand items -> 2).
   var threeHands=MakeCharacter(2,50,0);
   threeHands.SelectedCardIDs.Add(new ClassCardID("c2"));
   threeHands.PerkIDs.Add(new PerkID("pHand"));
   threeHands.EquipedItemIDs.Add(new ItemID("h1"));
   threeHands.EquipedItemIDs.Add(new ItemID("h2"));
   threeHands.EquipedItemIDs.Add(new ItemID("h3"));
   controller.Characters.Add(threeHands);
   controller.SmallItemLimitChecks=0;
   var handResult=controller.Respec(threeHands.ID);
   Require(threeHands.EquipedItemIDs.Count==2&&threeHands.TuckedItemIDs.Count==1&&threeHands.TuckedItemIDs[0].Value=="h3","excess third one-hand weapon is moved to tucked items");
   Require(handResult.HasEvent<CampaignEvent.CharacterUnequipItem>()&&controller.SmallItemLimitChecks==1,"unequipping excess hand item notifies and checks small item limit");

   // 5. Losing AddOneAdditionalOneHandSlot perk with 1 two-hand + 1 one-hand weapon unequips the one-hand weapon.
   var twoPlusOne=MakeCharacter(2,50,0);
   twoPlusOne.SelectedCardIDs.Add(new ClassCardID("c2"));
   twoPlusOne.PerkIDs.Add(new PerkID("pHand"));
   twoPlusOne.EquipedItemIDs.Add(new ItemID("th1"));
   twoPlusOne.EquipedItemIDs.Add(new ItemID("h1"));
   controller.Characters.Add(twoPlusOne);
   controller.Respec(twoPlusOne.ID);
   Require(twoPlusOne.EquipedItemIDs.Count==1&&twoPlusOne.EquipedItemIDs[0].Value=="th1"&&twoPlusOne.TuckedItemIDs.Count==1&&twoPlusOne.TuckedItemIDs[0].Value=="h1","excess one-hand weapon paired with a two-hand weapon is unequipped");

   // 6. Disabling or unpatching restores stock behavior.
   enabled=false;
   var disabledHero=MakeCharacter(2,50,0);
   disabledHero.SelectedCardIDs.Add(new ClassCardID("c2"));
   disabledHero.PerkIDs.Add(new PerkID("p1"));
   controller.Characters.Add(disabledHero);
   controller.Respec(disabledHero.ID);
   Require(disabledHero.PerkIDs.Count==1&&disabledHero.PerkMarks==0,"when disabled, respec leaves perks untouched");

   enabled=true;
   harmony.UnpatchAll(harmony.Id);
   var restoredHero=MakeCharacter(2,50,0);
   restoredHero.SelectedCardIDs.Add(new ClassCardID("c2"));
   restoredHero.PerkIDs.Add(new PerkID("p1"));
   controller.Characters.Add(restoredHero);
   controller.Respec(restoredHero.ID);
   Require(restoredHero.PerkIDs.Count==1&&restoredHero.PerkMarks==0,"after unpatch, respec restores original behavior");

   // 7. Incompatible assembly degrades gracefully without throwing.
   var badDiagnostics=new List<string>();
   LanRespecPerks.Install(new Harmony("frosthaven.tests.respec-perks.bad"),typeof(object).Assembly,()=>true,badDiagnostics.Add);
   Require(badDiagnostics.Count==1,"incompatible assembly logs diagnostic instead of crashing startup");

   return 0;
  } catch(Exception e){
   Console.Error.WriteLine(e);
   return 1;
  }
 }
}
