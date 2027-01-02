// Native boundary stand-ins. Exercise real request/dispatch/credit and UI methods without live impressions.
using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using ZombieSurvivalRun;
namespace UnityEngine
{
 public static class AudioListener {public static bool pause;}
 public class AndroidJavaObject:IDisposable
 {
  public static int calls,token;
  public static readonly Queue<string> messages=new();
  public AndroidJavaObject(){}
  public static string units;
  public AndroidJavaObject(params object[] args){if(args.Length==3)units=args[2] as string;}
  public void Call(string method,params object[] args)
  { if(method=="show"){calls++;token=int.Parse((string)args[1]);} }
  public T Call<T>(string method)=>(T)(object)(messages.Count>0?messages.Dequeue():null);
  public void Dispose(){}
 }
 public class AndroidJavaClass:AndroidJavaObject
 {
  public AndroidJavaClass(string name){}
  public T GetStatic<T>(string name) where T:new()=>new T();
 }
}
namespace ZombieSurvivalRun
{
 public partial class ZSRGame
 {
#if ZSR_AD_TEST
  public void Dispatch(string message)
  { AndroidJavaObject.messages.Enqueue(message);Time.realtimeSinceStartup+=2;PollAds(); }
  public void Native()=>OpenAds();
  public int BannerWidth=>banner.width;
#endif
  public bool Offer()=>OfferRescue();
  public float shieldTimer,reloadTimer,shootTimer;
  public bool reloading;
  public int frameClock,settled;
  public class FX { public void SetPaused(bool p){} public void Pause(){} }
  public class Store { public int calls, saved;public void SetInt(string key,int value)=>saved=value;public void Save()=>calls++; }
  public Store progressStore=new();
  FX combatEffects=new(),chapterAir;
  public class Enemy {public ZombieType Kind;public Transform transform=new();}
  public List<Enemy> enemies=new();
  void RecycleZombie(Enemy enemy)=>enemies.Remove(enemy);
  void CancelGesture(){}
  void Finish(bool victory){settled++; State=ZSRState.Defeat;}
 }
}
static partial class Program
{
 static void CheckAdsOffline()
 {
  game.GoMenu();Draw();Tap("ПОДАРОК");
  Assert(HasText("Реклама пока недоступна"),"Gift screen without an ad");
  Assert(!Find("РЕКЛАМА   +100").interactable,"Disable unavailable daily claim");
  Tap("В МЕНЮ");
  game.Run=new();game.Level=1;game.Payout=400;game.State=ZSRState.Victory;
  Draw();
  Assert(HasText("РЕКЛАМА   ×2  •  Реклама пока недоступна"),"Double offer stays visible offline");
  game.State=ZSRState.Playing;game.Hero.Health=0;game.Elapsed=3;
  Assert(game.Offer(),"Rescue prompt visible offline");
  Draw();
  Assert(!Find("ПРОДОЛЖИТЬ ЗА РЕКЛАМУ").interactable,"Disable unavailable rescue");
  Tap("ЗАВЕРШИТЬ ЗАБЕГ");
  Assert(game.State==ZSRState.Defeat && game.Hero.Health==0,"Can always finish a lost run");
  game.Hero.Health=112;
  game.settled=0;
  Console.WriteLine("OFFLINE ADS PASS: disabled gift, double and rescue remain visible, and the player can exit.");
 }
#if ZSR_AD_TEST
 static void CheckAds()
 {
  var policy=new ZSRAdPolicy();
  policy.Loaded(3,true);
  for(int i=1;i<=5;i++)policy.Won(i);
  policy.Tick(179);
  policy.Won(6);policy.Won(7);
  Assert(!policy.Due,"Early interstitial");
  policy.Won(8);Assert(!policy.Due,"Cooldown");
  policy.Tick(1);Assert(policy.Due,"Third eligible victory");
  int ad=policy.Begin(Placement.Break);
  Assert(ad!=0 && policy.End(ad,false) && !policy.Due,"Consume once");
  for(int i=0;i<7;i++)Assert(ZSRAdPolicy.Gift(i)==new[]{100,150,200,300,450,650,1000}[i],"Gift value");
  Assert(ZSRAdPolicy.Next(6)==0 && !ZSRAdPolicy.Available(8,9) && ZSRAdPolicy.Available(11,9),"Calendar");
  Assert(ZSRAdPolicy.Add(999999998,500)==999999999,"Cap");
  game.gameObject=host;
  Assert(ZSRAdPolicy.Units(true)==ZSRAdPolicy.Demo,"Development ad IDs");
#if ZSR_PLAY_DEMO
  const string expected=ZSRAdPolicy.Demo;
#else
  const string expected="R-M-20779093-1,R-M-20779093-2,R-M-20779093-6,R-M-20779093-4,R-M-20779093-3";
#endif
  Debug.isDebugBuild=false;
  game.Native();
  Assert(AndroidJavaObject.units==expected,"Non-development ad IDs at JNI boundary");
  Console.WriteLine("PLAY IDS PASS " + expected);
  game.GoMenu();game.SaveLessons(-1);
  game.Dispatch("ready2");Draw();Tap("ПОДАРОК");
  Assert(HasText("YANDEX  •  TEST")==(expected==ZSRAdPolicy.Demo),"Gift badge");
  Debug.isDebugBuild=true;
  Dump(Path.Combine(Output,"ad-gift.json"));
  int start=game.Coins;
  game.RequestAd(Placement.Gift);game.RequestAd(Placement.Gift);
  Assert(AndroidJavaObject.calls==1 && AudioListener.pause,"Concurrent show");
  game.Dispatch("close1");Assert(game.Coins==start && !AudioListener.pause,"Cancel");
  game.Dispatch("ready2");game.RequestAd(Placement.Gift);
  game.Dispatch("grant1");Assert(game.Ads.Busy && game.Coins==start,"Stale reward");
  game.Dispatch("grant2");game.Dispatch("grant2");
  Assert(game.Coins==start+100 && game.progressStore.saved==game.Coins && !game.GiftAvailable && game.GiftStep==1,"Daily credit");
  game.Dispatch("ready2");game.RequestAd(Placement.Gift);Assert(!game.Ads.Busy,"Daily lock");
  game.GiftOpen=false;game.Run=new();game.Level=1;game.State=ZSRState.Victory;
  game.SaveLessons(7);game.replayAtStart=false;game.ClearedLevel=1;game.UnlockedLevel=2;
  game.Weapon=WeaponType.Pistol;game.SetWeaponRank(WeaponType.Pistol,1);
  game.Payout=575;game.Dispatch("ready1");Draw();
  Assert(HasText("В АРСЕНАЛ") && HasText("РЕКЛАМА   ×2   +575"),"First win offers both optional ad and lesson");
  Tap("В АРСЕНАЛ");Assert(game.State==ZSRState.Arsenal && !game.Ads.Busy,"Never gate the tutorial on an impression");
  game.SaveLessons(-1);game.replayAtStart=null;
  game.Level=10;game.ClearedLevel=150;game.UnlockedLevel=151;game.State=ZSRState.Victory;
  game.Payout=345;game.Dispatch("ready1");Draw();
  Dump(Path.Combine(Output,"ad-double.json"));
  game.RequestAd(Placement.Double);game.Dispatch("grant3");
  game.Dispatch("ready1");game.RequestAd(Placement.Double);
  Assert(game.Coins==start+445 && !game.Ads.Busy,"Double once");
  game.State=ZSRState.Playing;game.Hero.Health=0;game.Hero.MaxHealth=112;game.Elapsed=3;game.Run.Burn(18);
  game.enemies.Add(new());game.enemies.Add(new(){Kind=ZombieType.Boss});
  Assert(game.Offer(),"Rescue offer even before load");
  game.Dispatch("ready0");Draw();
  Dump(Path.Combine(Output,"ad-rescue.json"));
  Tap("ПРОДОЛЖИТЬ ЗА РЕКЛАМУ");game.Dispatch("grant4");
  Assert(game.IsRunning && game.Run.AcidDamage(4f)==0 && game.Hero.Health==68 && game.shieldTimer==3 && game.Ammo==game.Magazine &&
   game.enemies.Count==1 && game.enemies[0].Kind==ZombieType.Boss && game.settled==0,"Rescue state");
  game.Hero.Health=0;game.Dispatch("ready0");Assert(!game.Offer(),"One rescue");
  game.Ads.Start();Assert(game.Offer(),"Next run");
  game.RequestAd(Placement.Rescue);game.Dispatch("close5");game.Dispatch("grant5");
  Assert(game.settled==1 && game.State==ZSRState.Defeat && game.Hero.Health==0,"No reward after dismissal");
  game.Ads.Start();game.State=ZSRState.Victory;
  game.Ads.Won(6);game.Ads.Won(7);game.Ads.Won(8);game.Ads.Tick(180);
  game.Dispatch("ready3");Draw();Tap("В МЕНЮ");
  Assert(game.State==ZSRState.Victory && game.Ads.Busy,"Hold transition");
  game.Dispatch("close6");Assert(game.State==ZSRState.Menu && !game.Ads.Busy,"Return after break");
  game.State=ZSRState.Levels;Draw();
  Assert(game.BannerWidth>0,"Reserve adaptive banner");
  game.GoMenu();Draw();Assert(game.BannerWidth==0,"Remove banner");
  Console.WriteLine("ADS PASS: real managed screens, cooldown, gift cycle, cancellation, stale and duplicate callbacks, cap, double, rescue, boss retention, offline and failed rescue.");
 }
#endif
}
