// Minimal layout and callback simulation. Unity rendering and native input are not represented.
using System;
using System.Collections.Generic;
using System.Linq;
namespace UnityEngine
{
 // Count setter calls made by the real interface, independent of native uGUI internals.
 public static class HudWrites {
  public static int Size,Position,Visibility,Color,Interactable;
  public static void Clear() { Size=Position=Visibility=Color=Interactable=UI.Text.Writes=0; }
  public static int Total=>Size+Position+Visibility+Color+Interactable+UI.Text.Writes;
 }
 public class Object { protected static void Destroy(Object obj) {} protected static T FindFirstObjectByType<T>() where T:class => null; }
 public class Component:Object { public GameObject gameObject; public Transform transform=>gameObject.transform; public T GetComponent<T>() where T:class=>gameObject.GetComponent<T>(); }
 public sealed class DefaultExecutionOrder:Attribute {
   public readonly int order;
   public DefaultExecutionOrder(int value) => order=value;
 }
 public class MonoBehaviour:Component {}
 public class GameObject:Object {
   public string name; public Transform transform; public bool activeInHierarchy=>activeSelf;public bool activeSelf=true; public readonly List<Component> components=new();
   public GameObject(string name,params Type[] types) {this.name=name;transform=types.Contains(typeof(RectTransform))?new RectTransform():new Transform(); transform.gameObject=this;components.Add(transform); foreach(var type in types.Where(t=>t!=typeof(RectTransform))) Add(type);}
   Component Add(Type t) {var c=(Component)Activator.CreateInstance(t);c.gameObject=this;components.Add(c);return c;}
   public T AddComponent<T>() where T:Component,new()=>(T)Add(typeof(T)); public T GetComponent<T>() where T:class=>components.OfType<T>().FirstOrDefault(); public void SetActive(bool value){HudWrites.Visibility++;activeSelf=value;}
 }
 public class Transform:Component { public Vector3 position; public Transform parent; public List<Transform> children=new(); public Vector3 localScale=Vector3.one; public void SetParent(Transform p,bool stays) {parent?.children.Remove(this);parent=p;parent.children.Add(this);} }
 public class RectTransform:Transform {
  public Vector2 anchorMin,anchorMax,offsetMin,offsetMax,pivot;
  Vector2 position,size;
  public Vector2 anchoredPosition {get=>position;set{HudWrites.Position++;position=value;}}
  public Vector2 sizeDelta {get=>size;set{HudWrites.Size++;size=value;}}
  public bool Stretch=>anchorMin.x==0 && anchorMin.y==0 && anchorMax.x==1 && anchorMax.y==1;
  public Rect rect=>Stretch?(parent is RectTransform rt?rt.rect:new Rect(0,0,390f*Screen.width/Screen.height*844f/390f,844f)):new Rect(0,0,sizeDelta.x,sizeDelta.y);
 }
 public struct Vector2 {public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} public static Vector2 zero=>new(0,0);public static Vector2 one=>new(1,1);public static Vector2 down=>new(0,-1);public static Vector2 operator *(Vector2 a,float b)=>new(a.x*b,a.y*b);public static Vector2 operator -(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);}
 public struct Vector3 {public float sqrMagnitude=>x*x+y*y+z*z; public static Vector3 operator -(Vector3 a,Vector3 b)=>a+b*(-1);public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} public static Vector3 one=>new(1,1,1);public static Vector3 forward=>new(0,0,1); public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);}
 public struct Vector4 {public Vector4(float a,float b,float c,float d) {}}
 public record struct Rect(float x,float y,float width,float height) { public float xMin=>x; public float yMax=>y+height; }
 public struct Color {public float r,g,b,a; public Color(float r,float g,float b,float a=1){this.r=r;this.g=g;this.b=b;this.a=a;} public static Color clear=>new(0,0,0,0); public static Color white=>new(1,1,1); public static Color Lerp(Color a,Color b,float t)=>new(a.r+(b.r-a.r)*t,a.g+(b.g-a.g)*t,a.b+(b.b-a.b)*t,a.a+(b.a-a.a)*t);}
 public static class Mathf {public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);public static float Clamp01(float a)=>Math.Clamp(a,0,1); public static float MoveTowards(float a,float b,float d)=>Math.Abs(a-b)<=d?b:a+Math.Sign(b-a)*d; public static int Min(int a,int b)=>Math.Min(a,b); public static float Abs(float v)=>Math.Abs(v); public static int Clamp(int value,int a,int b)=>Math.Clamp(value,a,b); public static int Max(int a,int b)=>Math.Max(a,b);public static float Max(float a,float b)=>Math.Max(a,b); public static float Min(float a,float b)=>Math.Min(a,b);public static int RoundToInt(float a)=>(int)Math.Round(a);public static int CeilToInt(float a)=>(int)Math.Ceiling(a);}
 public static class Screen {public static int width=390,height=844;public static Rect safeArea=new(0,0,390,844);}
 public static class Time {public static float realtimeSinceStartup;public static float unscaledDeltaTime=1f/60;}
 public class Texture2D:Object {public string path;public int width,height;}
 public class Font:Object {public string path; public static Font CreateDynamicFontFromOSFont(string[] names,int size)=>new();}
 public enum FontStyle {Normal,Bold,BoldAndItalic} public enum TextAnchor{MiddleCenter,MiddleLeft,MiddleRight,UpperLeft,UpperCenter,UpperRight} public enum HorizontalWrapMode{Wrap} public enum VerticalWrapMode{Truncate}
 public enum SpriteMeshType{FullRect} public enum RenderMode{ScreenSpaceOverlay}
 public class Sprite:Object {public Texture2D Texture;public static Sprite Create(Texture2D t,Rect r, Vector2 pivot,float ppu,uint ext,SpriteMeshType mesh,Vector4 border)=>new(){Texture=t};}
 public class Canvas:Component {public RenderMode renderMode;public int sortingOrder;}
 public class CanvasGroup:Component {public float alpha=1;public bool blocksRaycasts=true,interactable=true;}
 public static class Debug {public static bool isDebugBuild=true; public static void LogWarning(string message)=>throw new Exception(message); }
 public sealed class AudioClip:Object {public string path;}
 public sealed class AudioSource:Component
 {
    public AudioClip clip;
    public bool playOnAwake,paused,playing;
    public bool isPlaying => playing && !paused;
    public float spatialBlend,volume;
    public int priority,starts;
    public void Play(){playing=true;starts++;}
    public void Stop(){playing=paused=false;}
    public void Pause(){paused=true;}
    public void UnPause(){paused=false;}
 }
 public enum SystemLanguage { Russian, Spanish, French, Portuguese, German, English, Unknown }
 public static class Application {public static bool isFocused=true; public static SystemLanguage systemLanguage=SystemLanguage.Russian; }
 public static class PlayerPrefs {
    static readonly Dictionary<string,string> saved=new();
    public static string GetString(string key,string fallback)=>saved.TryGetValue(key,out var s)?s:fallback;
    public static void SetString(string key,string value)=>saved[key]=value;
    public static void Save(){}
 }
 public sealed class TextAsset:Object { public string text; }
 public static class Resources {
   public static string Missing;
   public static int LanguageLoads;
   public static int FallbackCoversLoaded;
   public static T Load<T>(string p) where T:Object,new() {
     if(typeof(T)==typeof(TextAsset)){
       LanguageLoads++;
       string source=System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("ZSR_QA_RESOURCES"),p+".txt");
       return p==Missing || !System.IO.File.Exists(source) ? null : new TextAsset{text=System.IO.File.ReadAllText(source)} as T;
     }
     if(typeof(T)==typeof(AudioClip)){
       var sound=System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("ZSR_QA_RESOURCES"),p+".ogg");
       if(!System.IO.File.Exists(sound))return null;
       return new AudioClip{path=p} as T;
     }
     if(p.StartsWith("UI/campaign_cover_")) FallbackCoversLoaded++;
     if(typeof(T)==typeof(Font))return new Font{path=p} as T;
     int w=256,h=96; if(p=="UI/loft"){w=1536;h=1024;} else if(p=="UI/crew"){w=1774;h=887;} else if(p.Contains("campaign_cover_")){w=720;h=738;} else if(p.Contains("Horizon")){w=1024;h=512;} else if(p.Contains("wallpaper")){w=780;h=1688;} else if(p.EndsWith("eva")){w=444;h=668;} else if(p.EndsWith("max")){w=432;h=645;}
     string file=System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("ZSR_QA_RESOURCES"),p+".png");
     if(System.IO.File.Exists(file)){
       byte[] bytes=System.IO.File.ReadAllBytes(file);
       w=(bytes[16]<<24)|(bytes[17]<<16)|(bytes[18]<<8)|bytes[19];
       h=(bytes[20]<<24)|(bytes[21]<<16)|(bytes[22]<<8)|bytes[23];
     }
     return new Texture2D{path=p,width=w,height=h} as T;
   } public static T GetBuiltinResource<T>(string name) where T:Object,new()=>new();
 }
}
namespace UnityEngine.UI {
 using UnityEngine;
 public class Graphic:Component{public bool raycastTarget=true;Color tint; public Color color {get=>tint;set{HudWrites.Color++;tint=value;}} public RectTransform rectTransform=>(RectTransform)transform;}
 public class Image:Graphic{public enum Type{Sliced} public Sprite sprite; public Type type;}
 public class RawImage:Graphic{public Texture2D texture;public Rect uvRect=new(0,0,1,1);}
 public class Text:Graphic{
   public static int Writes;
   string valueText;
   public string text { get=>valueText; set { Writes++; valueText=value; } }
   public Font font;public int fontSize;public FontStyle fontStyle;public TextAnchor alignment;public HorizontalWrapMode horizontalOverflow;public VerticalWrapMode verticalOverflow;public bool resizeTextForBestFit;public int resizeTextMinSize,resizeTextMaxSize;
 }
 public struct ColorBlock{public Color normalColor,highlightedColor,pressedColor,selectedColor,disabledColor;public float fadeDuration,colorMultiplier;}
 public struct Navigation { public enum Mode {None, Automatic} public Mode mode; }
 public class Button:Component{public Navigation navigation;public Graphic targetGraphic;bool enabled=true; public bool interactable {get=>enabled;set{HudWrites.Interactable++;enabled=value;}}public ColorBlock colors;public readonly Listener onClick=new(); public class Listener {Action callback;public void AddListener(Action action)=>callback+=action;public void Invoke()=>callback?.Invoke();}}
 public class GraphicRaycaster:Component{}
 public class CanvasScaler:Component{public enum ScaleMode{ScaleWithScreenSize} public enum ScreenMatchMode{MatchWidthOrHeight}; public ScaleMode uiScaleMode;public Vector2 referenceResolution;public ScreenMatchMode screenMatchMode;public float matchWidthOrHeight;}
}
namespace UnityEngine.EventSystems { using UnityEngine; public class EventSystem:Component{public static EventSystem current=new();public GameObject currentSelectedGameObject;public void SetSelectedGameObject(GameObject go){currentSelectedGameObject=go;} } public class StandaloneInputModule:Component{public bool enabled;} }
namespace UnityEngine.InputSystem { public class Keyboard{public static Keyboard current;public Key escapeKey=new();} public class Key{public bool wasPressedThisFrame;} }
namespace UnityEngine.InputSystem.UI {public class InputSystemUIInputModule:UnityEngine.Component{} }
namespace ZombieSurvivalRun {
 using UnityEngine;
 public enum ZSRState{Menu,Heroes,Arsenal,Bonuses,Items,Levels,Playing,Paused,Victory,Defeat,Briefing,Base,Modes,Journal}
 internal enum ZSRNoticePriority{Status,Damage,Threat}
 public enum ZSRDamageKind{Bite,Claw,Acid,Collision,Slam}
 public enum ZombieType{Walker,Runner,Armored,Brute,Toxic,Crawler,Boss}
 public enum WeaponType{Pistol,Rifle,Shotgun,Minigun} public enum ItemType{Medkit,Grenade,Drone,Armor}
 public class HeroModel{public Transform transform=new();public int Health=112,MaxHealth=112;public float PositionX=0;public bool IsUsingItem;}
 // The managed UI test observes the request. No native renderer runs here.
 public class ZSRApartment:MonoBehaviour {
   public int Selected,Cleared;
   public void Open(int hero,int cleared,bool economy) {
     Selected=hero;Cleared=cleared;
     GetComponent<UnityEngine.UI.RawImage>().texture=new Texture2D{path="ApartmentView",width=2*ZSRApartmentPlan.ViewWidth,height=2*ZSRApartmentPlan.ViewHeight};
   }
 }
 public partial class ZSRGame:MonoBehaviour {
   internal float HudTouchFloor,Elapsed;
   internal float LevelLength=>Expedition.Duration(Run.route,Plan.Duration,Run.stage);
   internal ExpeditionRun Run=new();
   internal void EnterBase()=>State=ZSRState.Base;
   internal void OpenModes()=>State=ZSRState.Modes;
   internal void OpenJournal()=>State=ZSRState.Journal;
   internal int muteVoice;
   internal int sightings,foundStrain;
   internal readonly System.Collections.Generic.Dictionary<string,int> records = new();
   internal int Read(string key,int fallback=0)=>records.TryGetValue(key,out int value)?value:key=="encounters"?sightings:key=="strain"+foundStrain?1:key=="muteVoice"?muteVoice:key=="mods"+(int)Weapon?ModMask:fallback;
   internal int Slot(int i)=>i;
   public int GateRank;
   public void UpgradeGates(){if(GateRank<Expedition.GateMax && UnlockedLevel>=Expedition.NextGateLevel(GateRank) && Coins>=Expedition.GateCost(GateRank)) Coins-=Expedition.GateCost(GateRank++);}
   internal int Price(int i,bool weapon)=>weapon ? ((ModMask&(1<<i))!=0 || UnlockedLevel<Expedition.ModuleLevel(i,WeaponUnlockLevel(Weapon)) ? 0 : Expedition.ModulePrice(i,ClearedLevel)) : 1400+200*i;
   internal int ModMask;
   internal int Lessons=>Read("lessons",-1);
   internal int Modules(WeaponType gun)=>Read("mods"+(int)gun);
   void Write(string key,int value)=>records[key]=value;
   void WriteWallet(){}
   internal string Ending=>ZSRChronicle.Ending(Read("choice"));
   internal void Buy(int i,bool weapon){}
   internal void Equip(int i,int n){}
   internal void Choose(int n)=>AdvanceDialogue();
   internal void Launch(Route route,bool horde=false){Run=new ExpeditionRun{route=route,day=Expedition.Day};LoadTrail(Run);Run.horde=horde && Run.CanChooseHorde;State=ZSRState.Playing;}
   internal int qualityChanges;
   void ApplyQuality()=>qualityChanges++;
   internal string RunResult=>"";
   internal int StarsThisRun=>3;
   internal int Extra=>0;
   internal int SkillCalls; internal void Skill(){SkillCalls++;}
   internal int Stock(int i)=>i==0?Medkits:i==1?Grenades:Drones;
   internal void UseSlot(int i){if(i==0)UseMedkit();else if(i==1)ThrowGrenade();else UseDrone();}
   internal const float RunLaneLimit=4.3f;
   internal ZSRBossStrike Strike;
   internal int AcidReads; bool acid;
   internal bool AcidThreat {get{AcidReads++;return acid;} set=>acid=value;}
   internal float StrikeSeconds;
   internal bool TryGetBossStrike(out ZSRBossStrike strike,out float seconds)
   { strike=Strike;seconds=StrikeSeconds;return BossAlive&&seconds>0f; }
   public static ZSRGame Instance=new(); public const int MaxLevels=1000; public const int GateHealAmount=45; public const float RapidFireInterval=.62f,MagnetRadius=3.6f; public const int MaxUpgradeLevel=20;
   public int ClearedLevel=1,Payout=421; internal bool? replayAtStart; public bool Replaying=>replayAtStart ?? Level<=ClearedLevel;
   internal ZSRLevelPlan Plan=>new(Level); public bool IsBossLevel=>Plan.IsBoss;
   internal bool HasStoryBeat=>ZSRStory.TryGet(Level,out _);
   internal ZSRStory.Beat StoryBeat { get { ZSRStory.TryGet(Level,out var beat); return beat; } }
   internal ZSRNoticePriority CurrentNoticePriority; public int DialogueIndex; public float DamageFlash,DamageOffsetX;public ZSRDamageKind LastDamageKind;
   internal ZSRStory.Beat Briefing { get {ZSRStory.TryBriefing(Level,out var b);return b;} }
   public void SkipReplayDialogue(){if(Replaying && Level!=990) State=ZSRState.Playing;}
   public void AdvanceDialogue(){if(DialogueIndex++==1)State=ZSRState.Playing;}
   public int ReplayLevel { get {int candidate=Math.Min(ClearedLevel, Level-1);return candidate>1&&new ZSRLevelPlan(candidate).IsBoss?candidate-1:candidate;} }
   public int CampaignUpgradeCap=>ZSRLevelPlan.UpgradeCap(UnlockedLevel);
   public static int MaximumItemRank(ItemType item)=>item==ItemType.Medkit?8:20;
   public int ItemUpgradeCap(ItemType item)=>ZSRLevelPlan.UpgradeCap(UnlockedLevel,item==ItemType.Medkit);
   public (int speaker,string line) Radio=(0,null); internal ZSRPace Pace; public float PaceRecharge;
   readonly Dictionary<WeaponType,int> weaponLevels=new();
   readonly HashSet<WeaponType> ownedWeapons=new(){WeaponType.Pistol,WeaponType.Rifle};
   readonly Dictionary<ItemType,int> items=new();
   public static int ItemStartCount(ItemType i,int l)=>i==ItemType.Drone?(l>=4?2:1):1+l/2;
   public static int MedkitHealth(int l)=>40+l*18; public static int GrenadeDamage(int l)=>105+l*38;
   public static float GrenadeRadius(int l)=>4.6f+.42f*l; public static float DroneDuration(int l)=>10f+2*l;
   public static int DroneDamage(int l)=>22+l*12; public static float ShieldSeconds(int l)=>8f+(l-1)*1.5f;
   public static float ArmorReduction(int l)=>(l-1)*.06f;
   public int WeaponLevelFor(WeaponType w)=>weaponLevels.GetValueOrDefault(w,1); public int WeaponUpgradeCost(WeaponType w)=>ZSRLevelPlan.WeaponRankCost(WeaponLevelFor(w));
   public void SetWeaponRank(WeaponType w,int rank)=>weaponLevels[w]=rank;
   public void UpgradeWeapon(WeaponType w){int cost=WeaponUpgradeCost(w);if(WeaponOwned(w)&&Coins>=cost){weaponLevels[w]=WeaponLevelFor(w)+1; Coins-=cost;}}
   public ZSRState State=ZSRState.Menu;public readonly HeroModel Hero=new(); public int Coins=2719, Level=2, UnlockedLevel=6,SelectedHero=1,Earned=245,Eliminated=18,Ammo=4,Magazine=30,Medkits=2,Grenades=1,Drones=1;public WeaponType Weapon=WeaponType.Pistol; public int WeaponLevel=>WeaponLevelFor(Weapon);public int UpgradeCost=>WeaponUpgradeCost(Weapon);
   public bool IsReloading=false,BossAlive=false;public bool IsRunning=>State==ZSRState.Playing; public float BossHealthFraction=.62f,DroneSeconds=0,Progress=.57f,ReloadProgress;
   public string MusicLabel="МУЗЫКА ВКЛ",CurrentNotice="";public int Chapter=>Plan.Environment;public string LevelTitle=>Level>15?Plan.District.ToUpperInvariant():Level switch {5=>"МУТАНТ У ВОРОТ",7=>"ПРОРЫВ К КВАРТАЛАМ",12=>"ВОЕННЫЙ КОРИДОР",_=>"ТЁМНЫЙ ПРОСПЕКТ"};
   public float BonusDuration(BonusKind k)=>k switch{BonusKind.DoubleDamage=>10,BonusKind.RapidFire=>11,BonusKind.Shield=>8,BonusKind.Magnet=>12,BonusKind.Turret=>12,_=>0};
   public float DamageSeconds, RapidSeconds;
   public float BonusRemaining(BonusKind k)=>State==ZSRState.Playing?(k==BonusKind.Shield?7:k==BonusKind.DoubleDamage?DamageSeconds:k==BonusKind.RapidFire?RapidSeconds:0):0;
   public void SelectHero(int value)=>SelectedHero=value;public void SelectWeapon(WeaponType w){if(!WeaponLevelUnlocked(w))return; if(!WeaponOwned(w)){if(Coins<WeaponPrice(w))return;Coins-=WeaponPrice(w);ownedWeapons.Add(w);} Weapon=w;}public void SelectLevel(int l)=>Level=Math.Clamp(l,1,UnlockedLevel);public void StartLevel(int l){if(l>UnlockedLevel)return;SelectLevel(l);State=ZSRState.Playing;}
   public void GoMenu()=>State=ZSRState.Menu;public void GoHeroes()=>State=ZSRState.Heroes;public void GoArsenal()=>State=ZSRState.Arsenal;public void GoBonuses()=>State=ZSRState.Bonuses;public void GoItems()=>State=ZSRState.Items;public void GoLevels()=>State=ZSRState.Levels;
   public void TogglePause()=>State=State==ZSRState.Playing?ZSRState.Paused:ZSRState.Playing;public void Retry()=>StartLevel(Level);public void NextLevel()=>StartLevel(Level+1);
   public bool IsTesting { get; private set; }
   public bool Training;
   public void ToggleTraining(){ Training=!Training; IsTesting=Training; }
   public void ToggleTestProgress()=>IsTesting=!IsTesting;
   public int ItemLevel(ItemType i)=>items.GetValueOrDefault(i,1);public int ItemUpgradeCost(ItemType i)=>(i switch {ItemType.Medkit=>950,ItemType.Grenade=>1100,ItemType.Drone=>1350,_=>1500})*ItemLevel(i);public string ItemDescription(ItemType i)=>"Уровень модуля";public void UpgradeItem(ItemType i){Coins-=ItemUpgradeCost(i);items[i]=ItemLevel(i)+1;} public void UpgradeWeapon(){} public bool WeaponLevelUnlocked(WeaponType w)=>UnlockedLevel>=WeaponUnlockLevel(w); public bool WeaponOwned(WeaponType w)=>ownedWeapons.Contains(w); public int WeaponUnlockLevel(WeaponType w)=>ZSRWeaponProfile.For(w).UnlockLevel; public int WeaponPrice(WeaponType w)=>ZSRWeaponProfile.For(w).Price;
   public int MedkitCalls,GrenadeCalls,DroneCalls;
   public void CycleMusic()=>MusicLabel="МУЗЫКА ВЫКЛ";
   public void UseMedkit(){MedkitCalls++;}public void ThrowGrenade(){GrenadeCalls++;}public void UseDrone(){DroneCalls++;}
 }

}
