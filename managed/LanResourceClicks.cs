using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace FrosthavenLan {
 // Share the campaign command dispatcher and ownership checks with item transfers.
 public static partial class LanItemTransfer {
  internal const string ResourceCommand="Campaign.Character.LanAddResource";
  static readonly string[] ResourceNames={
   "Gold","Lumber","Metal","Hide","Arrowvine","Axenut","Corpsecap","Flamefruit","Rockroot","Snowthistle"
  };
  const int FirstHerb=4;
  const int Increment=10;
  static readonly ConditionalWeakTable<object,object> BoundIcons=new ConditionalWeakTable<object,object>();

  // Wire codes 0..3 address the selected character, 4..9 the shared stockpile.
  static bool ValidResource(int code){
   return code>=0&&code<ResourceNames.Length;
  }

  static object ExecuteResource(Contract c,object mp,object command){
   var repo=InvokeUnwrapped(c.MpDefRepoGetter,mp);
   var player=InvokeUnwrapped(c.CommandPlayerIdGetter,command);
   InvokeUnwrapped(c.IsValidPlayer,mp,player);
   var campaign=InvokeUnwrapped(c.MpCampaignControllerGetter,mp);
   var state=InvokeUnwrapped(c.CampaignStateGetter,campaign);
   if(!IsInOutpost(c,state))throw c.CreateMultiplayerException("Resource clicks require outpost downtime");
   var data=InvokeUnwrapped(c.CommandGetData,command,repo,typeof(int),0);
   if(!(data is int)||!ValidResource((int)data))throw c.CreateMultiplayerException("Invalid resource");
   int code=(int)data;
   bool shared=code>=FirstHerb;
   object character=null;
   if(!shared){
    var id=InvokeUnwrapped(c.CommandGetData,command,repo,c.CharacterIdType,1);
    character=FindCharacter(c,state,id);
    if(character==null||Convert.ToInt32(c.CharPartyState.GetValue(character))!=c.PartyInParty)
     throw c.CreateMultiplayerException("Resource recipient must be in the party");
    VerifyPlayerAuthority(c,mp,player,character,id);
   }

   var owner=shared?c.CampaignOutpost.GetValue(state):character;
   var controller=shared?InvokeUnwrapped(RequireGetter(campaign.GetType(),"OutpostController"),campaign)
                        :InvokeUnwrapped(c.CampaignCharControllerGetter,campaign);
   MethodInfo action;
   object[] args;
   if(code==0){
    if((uint)RequireField(owner.GetType(),"Gold",typeof(uint)).GetValue(owner)>int.MaxValue-Increment)
     throw c.CreateMultiplayerException("Gold limit reached");
    action=RequireExactMethod(controller.GetType(),"Action_AddGold",typeof(void),character.GetType(),typeof(int));
    args=new object[]{character,Increment};
   } else {
    var resources=RequireField(owner.GetType(),"Resources");
    var field=RequireField(resources.FieldType,ResourceNames[code],typeof(int));
    if((int)field.GetValue(resources.GetValue(owner))>int.MaxValue-Increment)
     throw c.CreateMultiplayerException("Resource limit reached");
    var delta=Activator.CreateInstance(resources.FieldType);
    field.SetValue(delta,Increment);
    var types=shared?new[]{resources.FieldType}:new[]{character.GetType(),resources.FieldType};
    action=RequireExactMethod(controller.GetType(),"Action_AddResources",typeof(void),types);
    args=shared?new[]{delta}:new[]{character,delta};
   }
   object result;
   InvokeUnwrapped(c.CampaignBeginResult,campaign);
   try { InvokeUnwrapped(action,controller,args); }
   finally { result=InvokeUnwrapped(c.CampaignEndResult,campaign); }
   var response=c.MpResultCtor.Invoke(new[]{result,player});
   InvokeUnwrapped(c.PostProcessCampaignCommand,mp,result,command);
   return response;
  }

  internal static void SubmitResource(object view,object choreographer,int code,int button){
   var c=active;
   if(button!=0||c==null||!c.IsEnabled()||view==null||choreographer==null||!ValidResource(code))return;
   var campaign=c.ViewGameControllerGetter.Invoke(view,null);
   if(campaign==null||!IsInOutpost(c,c.CampaignStateGetter.Invoke(campaign,null)))return;
   object[] args=new object[]{code};
   if(code<FirstHerb){
    var character=c.ViewSelectedCharGetter.Invoke(view,null);
    if(character==null||Convert.ToInt32(c.CharPartyState.GetValue(character))!=c.PartyInParty||
       !CanControlInView(c,view,character))return;
    args=new object[]{code,c.CharIdGetter.Invoke(character,null)};
   }
   c.ChoreographerExecuteCommand.Invoke(choreographer,new object[]{ResourceCommand,args});
  }

  public static void AfterHeaderInit(object __instance){
   var c=active;
   if(c==null||!c.IsEnabled())return;
   try {
    var header=__instance.GetType();
    var scene=c.StateChoreographerGetter.ReturnType;
    var instance=AccessTools.Property(scene,"Instance");
    var view=RequireField(scene,"View");
    for(int code=0;code<ResourceNames.Length;code++){
     var bar=RequireField(header,code<FirstHerb?"_characterResources":"_outpostResources").GetValue(__instance);
     if(bar==null)continue;
     string name=ResourceNames[code];
     var element=RequireField(bar.GetType(),"_"+char.ToLowerInvariant(name[0])+name.Substring(1)).GetValue(bar);
     if(element==null)continue;
     var icon=RequireField(element.GetType(),"_icon").GetValue(element);
     if(icon==null)continue;
     int resource=code;
     BindIcon(icon,button=>{
      var current=instance.GetValue(null,null);
      if(current==null)return;
      if(resource==0&&button==1)ShowCardReset(view.GetValue(current),current);
      else SubmitResource(view.GetValue(current),current,resource,button);
     },c.Diagnostic);
    }
   } catch(Exception error){ c.Diagnostic("Resource header binding failed: "+error); }
  }

  static void BindIcon(object icon,Action<int> click,Action<string> diagnostic){
   object existing;
   if(BoundIcons.TryGetValue(icon,out existing))return;
   var go=AccessTools.Property(icon.GetType(),"gameObject").GetValue(icon,null);
   var triggerType=icon.GetType().Assembly.GetType("UnityEngine.EventSystems.EventTrigger",true);
   var trigger=AccessTools.Method(go.GetType(),"GetComponent",new[]{typeof(Type)}).Invoke(go,new object[]{triggerType})
    ??AccessTools.Method(go.GetType(),"AddComponent",new[]{typeof(Type)}).Invoke(go,new object[]{triggerType});
   var entries=(IList)AccessTools.Property(triggerType,"triggers").GetValue(trigger,null);
   var entryType=triggerType.GetNestedType("Entry");
   var entry=Activator.CreateInstance(entryType);
   var eventId=RequireField(entryType,"eventID");
   eventId.SetValue(entry,Enum.Parse(eventId.FieldType,"PointerClick"));
   var callback=RequireField(entryType,"callback").GetValue(entry);
   var add=callback.GetType().GetMethod("AddListener");
   var listener=CreateSingleArgDelegate(add.GetParameters()[0].ParameterType,data=>{
    try {
     var button=AccessTools.Property(data.GetType(),"button");
     if(button!=null)click(Convert.ToInt32(button.GetValue(data,null)));
    } catch(Exception error){ diagnostic("Resource click failed: "+error); }
   });
   add.Invoke(callback,new object[]{listener});
   AccessTools.Property(icon.GetType(),"raycastTarget").SetValue(icon,true,null);
   entries.Add(entry);
   BoundIcons.Add(icon,entry);
  }
 }
}
