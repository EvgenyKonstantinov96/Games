// Executes the real interface class with managed scene/UI stand-ins; not PlayMode.
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UI;
using ZombieSurvivalRun;

static partial class Program
{
 static readonly string Output=Environment.GetEnvironmentVariable("ZSR_QA_OUTPUT") ?? Path.GetTempPath();
 static ZSRInterface ui;
 static GameObject host;
 static readonly ZSRGame game=ZSRGame.Instance;
 static MethodInfo Method(string name)=>typeof(ZSRInterface).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);
 static void Invoke(string name,params object[] args)=>Method(name).Invoke(ui,args);
 static void Assert(bool condition,string message){if(!condition)throw new Exception(message);}
 static IEnumerable<GameObject> Active(Transform t) {
  if(!t.gameObject.activeSelf) yield break;
  yield return t.gameObject;
  foreach(var child in t.children) foreach(var descendant in Active(child)) yield return descendant;
 }
 static IEnumerable<Button> Buttons()=>Active(host.transform).Select(o=>o.GetComponent<Button>()).Where(b=>b!=null);
 static Button Find(string label)=>Buttons().Single(b=>b.gameObject.name=="BUTTON: "+label);
 static Button Slot(int index)=>Buttons().Where(b=>b.gameObject.name=="BUTTON: ОСМОТР").ElementAt(index);
 static bool HasText(string value)=>Active(host.transform).Any(o=>o.GetComponent<Text>()?.text==value);
 static void CheckLoftTargets()
 {
  var controls=Buttons().Select(b=>(RectTransform)b.transform).ToArray();
  for(int i=0;i<controls.Length;i++)
  {
   var a=controls[i];
   float x=a.anchoredPosition.x,y=-a.anchoredPosition.y,w=a.sizeDelta.x,h=a.sizeDelta.y;
   Assert(x>=0 && y>=0 && w>=44 && h>=44 && x+w<=390 && y+h<=844,"Loft target "+a.gameObject.name);
   for(int j=0;j<i;j++)
   {
    var b=controls[j];
    float u=b.anchoredPosition.x,v=-b.anchoredPosition.y;
    Assert(x+w<=u || x>=u+b.sizeDelta.x || y+h<=v || y>=v+b.sizeDelta.y,
       "Overlapping loft targets "+a.gameObject.name+" / "+b.gameObject.name);
   }
  }
 }
 static void CheckPlate(string texture)
 {
  var card=Active(host.transform).Select(o=>o.GetComponent<RawImage>()).Single(o=>o?.texture?.path=="UI/"+texture);
  var size=card.rectTransform.sizeDelta;
  Assert(Math.Abs(size.x/size.y-card.texture.width/(float)card.texture.height)<.001f &&
         card.uvRect.width==1 && card.uvRect.height==1 && !card.raycastTarget,
         "Artwork stretched, cropped or intercepted input: "+texture);
 }
 static GameObject Current()=>Active(host.transform).Single(o=>o.name=="Current screen");
 static void Draw(){Invoke("Draw");Invoke("AnimatePage",.30f);}
 static void Dump(string path){
  var items=new List<object>();
  var canvas=(RectTransform)host.transform.children.First();
  Walk(canvas,0,0,1,canvas.rect.width,canvas.rect.height,items);
  File.WriteAllText(path,JsonSerializer.Serialize(new {width=canvas.rect.width,height=canvas.rect.height,items}));
 }
 static void Walk(Transform t,float px,float py,float scale,float pw,float ph,List<object> items){
  if(!t.gameObject.activeSelf)return;
  if(t is RectTransform rt){
   float x=px,y=py,w=pw,h=ph;
   if(!rt.Stretch){x+=rt.anchoredPosition.x*scale;y-=rt.anchoredPosition.y*scale;w=rt.sizeDelta.x*scale*rt.localScale.x;h=rt.sizeDelta.y*scale*rt.localScale.y;}
   scale*=rt.localScale.x;
   foreach(var graphic in t.gameObject.components.OfType<Graphic>()){
    float[] color={graphic.color.r,graphic.color.g,graphic.color.b,graphic.color.a};
    if(graphic is Text a){items.Add(new {kind="text",x,y,w,h,color,text=a.text,size=a.fontSize*scale,style=a.fontStyle.ToString(),align=a.alignment.ToString(),font=a.font?.path});}
    else if(graphic is RawImage b){items.Add(new {kind="raw",x,y,w,h,color,path=b.texture.path,uv=new[]{b.uvRect.x,b.uvRect.y,b.uvRect.width,b.uvRect.height}});}
    else if(graphic is Image c){items.Add(new {kind="image",x,y,w,h,color,path=c.sprite?.Texture.path,enabled=t.gameObject.GetComponent<Button>()?.interactable??true});}
   }
   foreach(var child in t.children)Walk(child,x,y,scale,w,h,items);
  }
 }
 static void Tap(string label) { var button=Find(label);Assert(button.interactable,label);button.onClick.Invoke();Draw(); }
 static void CheckHudChanges(int writes, string expected)
 {
  Text.Writes = 0;
  Invoke("UpdateHUD", game);
  Assert(Text.Writes == writes && HasText(expected), $"Expected {writes} text writes and '{expected}', got {Text.Writes}");
 }
 static void CheckHudTraffic(float pixelsPerUnit)
 {
  var tick=Method("UpdateHUD").CreateDelegate<Action<ZSRGame>>(ui);
  var bar=(RectTransform)Active(host.transform).Single(o=>o.name=="run progression").transform;
  const int frames=3600;
  game.Progress=0f;tick(game);
  HudWrites.Clear();
  float previous=bar.sizeDelta.x, worst=0;
  int changed=0;
  for(int frame=1;frame<=frames;++frame){
   game.Progress=frame/(float)frames;
   tick(game);
   float current=bar.sizeDelta.x;
   Assert(current>=previous,"Progress moved backwards");
   if(current!=previous)changed++;
   worst=Math.Max(worst,Math.Abs(current-175f*game.Progress)*pixelsPerUnit);
   previous=current;
  }
  Console.WriteLine($"HUD TRAFFIC {Screen.width}x{Screen.height}: {frames} isolated progress frames, {changed} changes, {HudWrites.Size} size calls, {HudWrites.Position} position, {HudWrites.Visibility} visibility, {HudWrites.Total} total monitored setters, worst error {worst:F3} px.");
  Assert(previous==175f && worst<=.26f,"Progress endpoint and quarter-pixel precision");
  Assert(changed==HudWrites.Total && changed<=Math.Ceiling(350*pixelsPerUnit),"Only visible progress increments should write");
  HudWrites.Clear();
  for(int i=0;i<120;++i)tick(game);
  Console.WriteLine($"HUD STATIC: {HudWrites.Total} monitored setter calls over 120 identical frames");
  Assert(HudWrites.Total==0,"Unchanged HUD repeatedly writes to views");
  game.Progress=.57f;
 }
 public static void Main(){
  System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
  host=new GameObject("host");ui=host.AddComponent<ZSRInterface>();Invoke("Awake");Draw();
  Assert(!Buttons().Any(b=>b.gameObject.name.Contains("СЮЖЕТ")),"No story control on home");
  CheckPlate("SurvivalTitle");
  Assert(Resources.FallbackCoversLoaded == 0, "Home loaded redundant fallback art alongside the full cover");
  Assert(Find("ПРОДОЛЖИТЬ").transform.children.Select(t=>t.gameObject.GetComponent<Text>())
       .Any(a=>a?.font?.path=="UI/ZSRButtonFont"),"Button uses the bundled bold font");
  Dump(Path.Combine(Output,"home.json"));
  Tap("СМЕНИТЬ");Assert(game.State==ZSRState.Heroes,"Home hero shortcut");Tap("МАКС");Assert(game.SelectedHero==0&&HasText("120 HP"),"Full Max portrait selects Max");Tap("ЕВА");Assert(game.SelectedHero==1&&HasText("100 HP"),"Full Eva portrait selects Eva");Dump(Path.Combine(Output,"heroes.json"));
  Tap("ОТКРЫТЬ АРСЕНАЛ");Assert(game.State==ZSRState.Arsenal,"Hero loadout shortcut");
  Assert(HasText("СНАРЯЖЕНИЕ ЕВЫ"),"Arsenal header includes the selected hero");
  int walletBeforeInspection=game.Coins;var equippedBeforeInspection=game.Weapon;
  int inspectionIndex=0;
  foreach(string weapon in new[]{"ПИСТОЛЕТ","АВТОМАТ","ДРОБОВИК","ПУЛЕМЁТ"}){
   Tap(weapon);
   var portraits=Active(host.transform).Select(o=>o.GetComponent<RawImage>())
      .Where(i=>i?.texture?.path.StartsWith("UI/Arsenal/")==true).ToArray();
   Assert(portraits.Length==4,"Keep all four accepted inventory selectors");
   var bare=Active(host.transform).Single(o=>o.name=="Bare weapon").GetComponent<RawImage>();
   Assert(!bare.raycastTarget && bare.texture.path=="UI/bench_"+new[]{"pistol","rifle","shotgun","minigun"}[inspectionIndex],
       "Show the correct updated 3D model before fitting any modules");
   foreach(var image in portraits){
    var rect=(RectTransform)image.transform;
    Assert(image.uvRect.x==0&&image.uvRect.y==0&&image.uvRect.width==1&&image.uvRect.height==1,
           "Full weapon silhouette: no inventory image crop");
    Assert(Math.Abs(rect.sizeDelta.x/rect.sizeDelta.y-image.texture.width/(float)image.texture.height)<.001,
           "Inventory portrait aspect is preserved");
   }
   Assert(Find(weapon).transform is RectTransform slot&&slot.sizeDelta.x==85&&slot.sizeDelta.y==85,
          "Four equally sized inventory selectors");
   Dump(Path.Combine(Output,"arsenal-inspection-"+(inspectionIndex++)+".json"));
  }
  Assert(game.Coins==walletBeforeInspection&&game.Weapon==equippedBeforeInspection,
         "Inspecting locked or owned portraits does not spend coins or change equipped weapon");
  Tap("ПУЛЕМЁТ");Assert(HasText("ОТ УР. 500")&&!Find("ОТКРОЕТСЯ НА УРОВНЕ 500").interactable,"Minigun milestone in arsenal");
  Dump(Path.Combine(Output,"arsenal-locked.json"));
  var shotgun=Find("ДРОБОВИК");UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(shotgun.gameObject);
  Tap("ДРОБОВИК");Assert(ReferenceEquals(UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject,Find("ДРОБОВИК").gameObject),"Inspection retains keyboard focus on new control");
  Assert(HasText(ZSRWeaponProfile.For(WeaponType.Shotgun).Role),"Whole weapon card changes inspection");
  foreach(var name in new[]{"АПТЕЧКА","ГРАНАТА","ДРОН","БРОНЯ"}){
   Tap("МОДУЛЬ "+name);
   Assert(game.State==ZSRState.Items && Active(host.transform).Count(t=>t.name=="selected item")==1 && game.Coins==walletBeforeInspection,"Module navigation must not spend coins");
   Tap("Арсенал");
  }
  Tap("Предметы");Draw();Dump(Path.Combine(Output,"items.json"));
  Tap("Главная");Tap("СНАРЯЖЕНИЕ");Assert(game.State==ZSRState.Arsenal,"Home loadout shortcut");
  Tap("Уровни");
  CheckPlate("SurvivalPlate");
  Assert(Buttons().Count(b=>char.IsDigit(b.gameObject.name[8]) && int.TryParse(b.gameObject.name.Substring(8),out _))==25,"Only one 25-level page");
  Assert(Find("1").interactable&&!Find("7").interactable,"Unlocked and locked levels");
  Tap("+100");
  Assert(HasText("Уровни 101–125")&&!Find("105").interactable&&game.Level==2,"Jump across locked districts");
  Assert(HasText("Район закрыт") && HasText("Для открытия пройдите уровень 100.") &&
         !Buttons().Any(b=>b.gameObject.name.Contains("ИГРАТЬ УРОВЕНЬ") || b.gameObject.name.Contains("ЗАРАБОТАТЬ")),
         "Locked pages must not start a run from a different district");
  Dump(Path.Combine(Output,"district-locked.json"));
  Tap("К ВЫБРАННОМУ УРОВНЮ  •  2");
  Assert(game.State==ZSRState.Levels && game.Level==2 && HasText("Уровни 1–25"), "Return to selection without launching");
  Tap("+100");
  Tap("К ФРОНТУ");
  Assert(HasText("Уровни 1–25")&&game.Level==6,"Return to the frontier");
  Tap("5");
  Assert(HasText("5  •  МУТАНТ У ВОРОТ"),"Select an unlocked boss");
  Dump(Path.Combine(Output,"district-selected.json"));
  Tap("ИГРАТЬ УРОВЕНЬ 5");
  game.State=ZSRState.Briefing;game.DialogueIndex=0;Draw();
  Assert(HasText("МАКС")&&HasText(game.Briefing.Max), "Readable opening Max");
  Dump(Path.Combine(Output,"dialogue-max.json"));
  Tap("ДАЛЕЕ  ›");
  Assert(HasText("ЕВА")&&HasText(game.Briefing.Eva), "Manual next speaker");
  Dump(Path.Combine(Output,"dialogue-eva.json"));
  Tap("НАЧАТЬ ЗАБЕГ");Assert(game.IsRunning,"Final confirmation starts HUD");
  game.State=ZSRState.Victory;Draw();Assert(HasText(game.StoryBeat.After),"Victory shows the aftermath");
  game.UnlockedLevel=1000;game.ClearedLevel=999;game.StartLevel(1000);Draw();
  Assert(HasText("УРОВЕНЬ 1000 / 1000")&&!game.HasStoryBeat,"Final boss HUD and no out-of-cadence story");
  game.State=ZSRState.Victory;
  foreach (int cleared in new[]{999, 1000})
  {
   game.ClearedLevel=cleared;
   Draw();
   Assert(HasText(ZSRStory.Epilogue) && HasText("КАМПАНИЯ ПРОЙДЕНА") && Find("ПОВТОРИТЬ").interactable,
          "A cleared finale and its replay must show the epilogue");
  }
  for(int branch=1;branch<=2;branch++)
  {
   game.records["choice"]=branch;Draw();
   Assert(HasText(ZSRChronicle.Ending(branch)) && !HasText(ZSRChronicle.Ending(3-branch)),"Only chosen ending");
   Dump(Path.Combine(Output,"ending-"+branch+".json"));
  }
  game.records.Remove("choice");
  // Use the real replay payout for the demonstration instead of a placeholder.
  int priorPayout=game.Payout, priorCoins=game.Coins;
  game.Payout=game.Plan.Payout(game.Earned,true,false,1f)+game.Extra;
  game.Coins+=game.Payout;game.Run.gap=12;game.Run.charge=48;
  Draw();Dump(Path.Combine(Output,"finale.json"));
  game.Payout=priorPayout;game.Coins=priorCoins;game.Run=new ExpeditionRun();
  game.State=ZSRState.Defeat;Draw();
  Assert(!HasText(ZSRStory.Epilogue), "Do not give away the ending on defeat");
  game.ClearedLevel=999;game.StartLevel(1000);Draw();
  foreach(string item in new[]{"medkit","grenade","drone"})
    Assert(Active(host.transform).Any(o=>o.GetComponent<RawImage>()?.texture?.path=="UI/kit_"+item),"Rendered field-kit image "+item);
  Assert(Active(host.transform).Any(o=>o.GetComponent<RawImage>()?.texture?.path=="UI/Arsenal/pistol"),
         "HUD uses the equipped Arsenal portrait");
  game.Hero.Health=80;Draw();
  CheckPlate("Arsenal/pistol");
  Assert(Active(host.transform).Count(o=>o.name=="health fill")==1,"Continuous health meter");
  CheckHudChanges(0, "HP 80");
  game.Earned++;CheckHudChanges(1, game.Earned.ToString());
  game.Hero.Health++;CheckHudChanges(1, "HP 81");
  game.Ammo--;CheckHudChanges(1, game.Ammo + " / " + game.Magazine);
  game.Medkits++;CheckHudChanges(1, game.Medkits.ToString());
  game.Grenades++;CheckHudChanges(1, game.Grenades.ToString());
  game.DroneSeconds=.8f;CheckHudChanges(1, "1с");
  Assert(!Find("ДРОН").interactable, "Active drone must disable paid redeployment");
  game.DroneSeconds=.1f;CheckHudChanges(0, "1с");
  game.DroneSeconds=0f;CheckHudChanges(1, "1");
  Assert(Find("ДРОН").interactable,"Drone control must recover when the countdown ends");
  Draw();
  CheckHudChanges(0, "HP 81");
  Assert(HasText(game.Earned.ToString()) && HasText(game.Ammo + " / " + game.Magazine),
         "New HUD must initialize every numeric field");
  Assert(Find("АПТЕЧКА").interactable&&Find("ГРАНАТА").interactable&&Find("ДРОН").interactable,"Available items accept input");
  Find("АПТЕЧКА").onClick.Invoke();Find("ГРАНАТА").onClick.Invoke();Find("ДРОН").onClick.Invoke();
  Assert(game.MedkitCalls==1&&game.GrenadeCalls==1&&game.DroneCalls==1,"Field-kit controls preserve exactly one callback");
  game.Medkits=game.Grenades=game.Drones=0;Draw();
  Assert(!Find("АПТЕЧКА").interactable&&!Find("ГРАНАТА").interactable&&!Find("ДРОН").interactable,"Empty stocks disable their controls");
  game.Medkits=2;game.Grenades=1;game.Drones=1;game.Hero.Health=112;Draw();
  Assert(!Find("АПТЕЧКА").interactable,"Full health preserves the medical charge");
  Dump(Path.Combine(Output,"hud.json"));
  game.IsReloading=true;game.ReloadProgress=.5f;Draw();
  var reloading=Active(host.transform).Single(o=>o.name=="weapon reload progress");
  Assert(HasText("ПЕРЕЗАРЯДКА")&&((RectTransform)reloading.transform).sizeDelta.x==65f&&
      !Active(host.transform).Any(o=>o.name=="notice contrast panel"),"Reload has one local ammo indicator and no road notice");
  game.CurrentNoticePriority=ZSRNoticePriority.Damage;
  game.Hero.Health=64;game.DamageFlash=.65f;game.LastDamageKind=ZSRDamageKind.Acid;game.CurrentNotice="КИСЛОТА  -6 HP";Draw();
  foreach (int side in new[]{-1,1})
  {
   game.DamageOffsetX=side;
   foreach(int x in new[]{-3,0,3})
   {
    game.Hero.PositionX=x; Invoke("UpdateHUD",game);
    float Alpha(string edge)=>Active(host.transform).Single(o=>o.name==edge+" damage feedback").GetComponent<Image>().color.a;
    Assert((Alpha("left")>0)==(side<0) && (Alpha("right")>0)==(side>0),"Damage changed sides after dodging");
   }
  }
  game.Hero.PositionX=0;
  var notice=(RectTransform)Active(host.transform).Single(o=>o.name=="notice contrast panel").transform;
  Assert(HasText("HP 64")&&HasText(game.CurrentNotice)&&notice.sizeDelta.x==266f&&
      notice.anchoredPosition.y==-113f,"Compact damage notice stays by the health HUD during reload");
  game.BossAlive=true;Draw();
  notice=(RectTransform)Active(host.transform).Single(o=>o.name=="notice contrast panel").transform;
  Assert(notice.anchoredPosition.y==-153f,"Notice clears the active boss bar");
  Assert(game.Level==1000 && HasText("БОСС  •  ПРАРОДИТЕЛЬ") && !HasText(game.LevelTitle),
      "Final boss is identified by enemy name, not the district");
  Dump(Path.Combine(Output,"hud-boss.json"));
  Assert(typeof(ZSRInterface).GetCustomAttribute<DefaultExecutionOrder>().order>30,"HUD follows late combat");
  Invoke("Update");
  game.Strike=new ZSRBossStrike(true,4.2f);game.StrikeSeconds=.43f;
  game.Hero.PositionX=4.2f;game.Hero.Health=58;Invoke("LateUpdate");
  Assert(HasText("HP 58"),"Present damage delivered after input in the same frame");
  game.Hero.Health=64;
  var countdown=Active(host.transform).Single(o=>o.name=="boss strike countdown");
  Assert(HasText("ПРИЦЕЛЬНЫЙ УДАР  •  ← ВЛЕВО")&&HasText(game.CurrentNotice)&&
      ((RectTransform)countdown.transform).sizeDelta.x==155f,"Edge strike, half windup, damage still visible");
  Dump(Path.Combine(Output,"hud-strike.json"));
  game.Hero.PositionX=0;Invoke("LateUpdate");
  Assert(HasText("ПРИЦЕЛЬНЫЙ УДАР  •  ВНЕ ЗОНЫ"),"Leaving the real strike strip updates the header");
  game.Strike=new ZSRBossStrike(false,-2f);game.Hero.PositionX=-3;Invoke("UpdateHUD",game);
  Assert(HasText("ШИРОКИЙ УДАР  •  ВПРАВО →"),"Wide shot at left rail only has a right exit");
  game.StrikeSeconds=0;game.Hero.PositionX=0;Invoke("UpdateHUD",game);
  Assert(HasText("БОСС  •  ПРАРОДИТЕЛЬ")&&!Active(host.transform).Contains(countdown),"Strike HUD clears on impact");
  Console.WriteLine("BOSS HUD PASS: edge exits, time bar, safe lane, concurrent damage and recovery.");
  game.BossAlive=false;Invoke("UpdateHUD",game);
  Assert(!HasText("БОСС  •  ПРАРОДИТЕЛЬ") && notice.anchoredPosition.y==-113f,
      "Boss bar clears and damage notice returns to the upper row");
  Dump(Path.Combine(Output,"hud-damage.json"));
  game.IsReloading=false;
  var signal=Active(host.transform).Single(o=>o.name=="notice signal").GetComponent<Image>();
  game.DamageFlash=0;Invoke("UpdateHUD",game);
  Assert(signal.color.g==1f && signal.color.r<1f,"Damage notice retains acid colour after flash");
  game.DamageFlash=.4f;game.BossAlive=true;
  game.AcidThreat=true;
  game.Pace=ZSRPace.Surge;game.PaceRecharge=ZSRRunPace.RechargeSeconds;
  game.DamageSeconds=6;Invoke("UpdateHUD",game);
  Assert(signal.color.g>.9f && signal.color.r<.8f && notice.sizeDelta.x==326 && notice.anchoredPosition.y==-153 &&
         HasText("ТОКСИН — СМЕНИ ПОЛОСУ"),"Live toxin instruction must be readable during damage");
  game.AcidThreat=false;Invoke("UpdateHUD",game);
  Assert(HasText(game.CurrentNotice)&&notice.sizeDelta.x==266,"Impact immediately restores the actual damage notice");
  game.AcidThreat=true;Invoke("UpdateHUD",game);
  var label="↑ РЫВОК +"+Mathf.RoundToInt((ZSRRunPace.SurgeScale-1)*100)+"%";
  Assert(HasText(label),"Surge caption must match gameplay");
  void CheckPaceWidth(float seconds, float width)
  {
      game.PaceRecharge=seconds;
      Invoke("UpdateHUD",game);
      Assert(Math.Abs(Meter("pace ready").rectTransform.sizeDelta.x-width)<.01f,"Active duration or cooldown width");
  }
  CheckPaceWidth(4.2f,84);
  CheckPaceWidth(3.2f,42);
  CheckPaceWidth(4.2f,84);
  float ShieldX()=>((RectTransform)Active(host.transform).Single(o=>o.GetComponent<Text>()?.text=="ЩИТ 7").transform.parent).anchoredPosition.x;
  Assert(ShieldX()==84,"Second bonus moves into second slot");
  Dump(Path.Combine(Output,"hud-threat.json"));
  float[] MeterWidths()=>Active(host.transform).Where(o=>o.name=="bonus remaining")
     .Select(o=>((RectTransform)o.transform).sizeDelta.x).OrderBy(w=>w).ToArray();
  game.RapidSeconds=11;Invoke("UpdateHUD",game);
  var combo=MeterWidths();
  Assert(combo.Length==3 && Math.Abs(combo[0]-40)<.01f && Math.Abs(combo[1]-59)<.01f &&
         combo[2]==67 && HasText("ТЕМП 11"),"Three independently scaled bonus clocks");
  game.RapidSeconds=10.6f;Invoke("UpdateHUD",game);
  Assert(MeterWidths()[2]<67 && HasText("ТЕМП 11"),"Meter must move inside one countdown second");
  game.DamageSeconds=0;Invoke("UpdateHUD",game);
  Assert(MeterWidths().Length==2 && HasText("ТЕМП 11"),"One bonus expiring cleared another");
  game.RapidSeconds=0;
  Console.WriteLine("BONUS HUD PASS: three clocks, subsecond fill and independent expiry.");
  game.AcidThreat=false;game.DamageSeconds=0;game.CurrentNotice="";game.CurrentNoticePriority=ZSRNoticePriority.Status;
  game.DamageFlash=0;game.Hero.Health=0;game.BossAlive=false;game.Pace=ZSRPace.Walk;
  Invoke("UpdateHUD",game);
  Assert(HasText("↓ ЛЁГКИЙ БЕГ") && ShieldX()==9 && !notice.gameObject.activeSelf,"Walk, expired bonus and hidden notice");
  Assert(!Find("АПТЕЧКА").interactable&&!Find("ГРАНАТА").interactable&&!Find("ДРОН").interactable,"Zero-HP input guard");
  CheckPaceWidth(3.2f,42);
  game.Pace=ZSRPace.Run;
  CheckPaceWidth(1.1f,42);
  Console.WriteLine("PACE HUD PASS: full start, half-duration on both actions, half recharge.");
  game.PaceRecharge=1.8f;game.Hero.Health=112;
  Invoke("UpdateHUD",game);
  Assert(HasText("МАНЁВР ЧЕРЕЗ 2 С"),"Cooldown after an active pace");
  game.PaceRecharge=0;Invoke("UpdateHUD",game);
  Assert(HasText("↑ РЫВОК     ↓ ЗАМЕДЛЕНИЕ"),"Ready after cooldown");
  Image Meter(string name)=>Active(host.transform).Single(o=>o.name==name).GetComponent<Image>();
  var health=Meter("health fill");
  var trail=Meter("health damage trail");
  Assert(Meter("pace ready").rectTransform.sizeDelta.x==84,"Full recharge indicator");
  game.DamageFlash=.65f;game.Hero.Health=42;Invoke("UpdateHUD", game);
  Assert(health.color.r==1 && health.color.g>.7f && trail.rectTransform.sizeDelta.x==289,"Low HP warns while trail holds");
  game.Hero.Health=12;Invoke("UpdateHUD",game);
  Assert(health.color.r==1 && health.color.g<.2f && Math.Abs(health.rectTransform.sizeDelta.x-289f*12/112)<.001f,
         "Critical HP warns without rounding health");
  game.DamageFlash=0;Invoke("UpdateHUD",game);
  Assert(trail.rectTransform.sizeDelta.x<289 && trail.rectTransform.sizeDelta.x>health.rectTransform.sizeDelta.x,"Trail settles");
  game.Hero.Health=112;Invoke("UpdateHUD",game);
  Assert(health.color.r<.3f && health.rectTransform.sizeDelta.x==289 && trail.rectTransform.sizeDelta.x==289,"Healed HP resets both bars");
  Console.WriteLine("HUD ALERT PASS: "+label+", recovery jog, cooldown, live acid threat and same-frame damage, bonus slot compaction and zero HP.");
  game.Weapon=WeaponType.Rifle;game.SetWeaponRank(WeaponType.Rifle,18);game.Coins=12000;game.State=ZSRState.Defeat;Draw();Dump(Path.Combine(Output,"defeat.json"));
  Assert(Active(host.transform).Any(o=>o.GetComponent<Text>()?.text.StartsWith("До улучшения оружия") == true),"Replay tips are based on the current upgrade shortfall");
  Tap("ЗАРАБОТАТЬ МОНЕТЫ  •  УР. 999");
  Assert(game.Level==999&&game.IsRunning,"Defeat shortcut launches prior unlocked replay");
  game.GoMenu();game.SelectLevel(1000);game.GoLevels();Draw();
  Assert(HasText("Уровни 976–1000") && Find("1000").interactable && !Find("+100").interactable,"Final page caps correctly");
  Dump(Path.Combine(Output,"late.json"));
  for(int page=40;page>=1;page--){
   int low=(page-1)*25+1, high=page*25;
   Assert(HasText("Уровни "+low+"–"+high) && Find(low.ToString()).interactable && Find(high.ToString()).interactable,
          "Accessible page "+page);
   if(page<40) Assert(HasText("Выберите уровень") && HasText("Пройдено 25 / 25") &&
        !Buttons().Any(b=>b.gameObject.name.Contains("ИГРАТЬ УРОВЕНЬ") || b.gameObject.name.Contains("ПОВТОРИТЬ УРОВЕНЬ")),
        "Unselected page controls at " + page);
   if(page>1){Buttons().Last(b=>b.gameObject.name=="BUTTON: ‹").onClick.Invoke();Draw();}
  }
  Assert(!Find("−100").interactable && Find("1").interactable,"First page caps at level 1");
  Tap("К ФРОНТУ");Assert(HasText("Уровни 976–1000"),"Frontier return from page 1");

  const string temporaryNotice="Тестовый режим без сохранения";
  Tap("ТЕСТ");Assert(HasText(temporaryNotice),"Temporary campaign notice");
  Tap("Главная");Assert(HasText(temporaryNotice),"Home must disclose temporary progress");
  Tap("Арсенал");Assert(HasText(temporaryNotice),"Temporary purchase notice");
  game.StartLevel(1000);Draw();Assert(HasText(temporaryNotice),"Temporary run notice");
  game.State=ZSRState.Victory;Draw();
  Assert(HasText("ТЕСТ  •  +"+game.Payout+" без сохранения"),"Temporary reward notice");
  Tap("В МЕНЮ");Tap("Уровни");Tap("ВЫЙТИ");Tap("Главная");
  Assert(!HasText(temporaryNotice),"Test mode exit restores normal home");

  game.Weapon=WeaponType.Rifle;game.GoArsenal();game.Coins=24500;game.SetWeaponRank(WeaponType.Rifle,8);Draw();
  Dump(Path.Combine(Output,"arsenal.json"));
  Assert(HasText("РАНГ 8 / 20")&&Buttons().Any(b=>b.interactable && b.gameObject.name.StartsWith("BUTTON: УЛУЧШИТЬ")),"Rank and upgrade quote");
  game.UnlockedLevel=35;game.SetWeaponRank(WeaponType.Rifle,5);Draw();
  Assert(!Find("РАНГ 6 С УР. 40").interactable &&
         !HasText(ZSRWeaponProfile.For(WeaponType.Rifle).Damage(5)+" → "+ZSRWeaponProfile.For(WeaponType.Rifle).Damage(6)),
         "A future rank is shown as locked without advertising an available damage upgrade");
  int shotgunPrice=game.WeaponPrice(WeaponType.Shotgun);
  game.UnlockedLevel=150;game.Coins=shotgunPrice-1;Draw();Tap("ДРОБОВИК");
  Assert(!Find("НЕ ХВАТАЕТ  ● 1").interactable&&HasText("НЕ ХВАТАЕТ МОНЕТ"),
         "Opened but unaffordable weapon is inspectable and explicitly shows the remaining price");
  Dump(Path.Combine(Output,"arsenal-insufficient.json"));
  game.Coins=shotgunPrice+1000;Draw();
  var purchase=Buttons().Single(b=>b.gameObject.name.StartsWith("BUTTON: КУПИТЬ И ВЗЯТЬ"));
  Assert(purchase.interactable,"Opened weapon can be bought once the full price is available");
  Dump(Path.Combine(Output,"arsenal-purchase.json"));
  purchase.onClick.Invoke();Draw();
  Assert(game.Weapon==WeaponType.Shotgun&&game.Coins==1000&&HasText("В ЗАБЕГЕ")&&
         !Buttons().Any(b=>b.gameObject.name.Contains("ВЗЯТЬ")),"Purchase spends the quoted price and refreshes the equipped state");
  int shotgunUpgrade=game.WeaponUpgradeCost(WeaponType.Shotgun);
  var upgradeButton=Buttons().Single(b=>b.gameObject.name.StartsWith("BUTTON: УЛУЧШИТЬ"));
  Assert(upgradeButton.interactable,"Equipped weapon has an available upgrade with sufficient funds");
  upgradeButton.onClick.Invoke();Draw();
  Assert(HasText("РАНГ 2 / 20")&&game.Coins==1000-shotgunUpgrade,"Improvement refreshes the shown rank and wallet");
  Dump(Path.Combine(Output,"arsenal-equipped.json"));
  game.SetWeaponRank(WeaponType.Shotgun,5);game.Coins=100000;Draw();
  Assert(!Find("РАНГ 6 С УР. 160").interactable,"Post-purchase rank gate uses the equipped weapon");
  game.UnlockedLevel=160;Draw();
  Assert(Buttons().Any(b=>b.interactable && b.gameObject.name.StartsWith("BUTTON: УЛУЧШИТЬ")),
         "Shotgun can upgrade on the disclosed level");
  // Reproduce the replay and settled wallet at the end of the review recording.
  game.ClearedLevel=24;game.Level=24;game.UnlockedLevel=25;
  game.SelectHero(0);game.Hero.Health=game.Hero.MaxHealth=132;
  game.Weapon=WeaponType.Rifle;game.Ammo=11;game.Magazine=30;game.Progress=1f;
  game.MusicLabel="МУЗЫКА ТИХО";game.Coins=18756;
  game.GoMenu();Draw();game.GoArsenal();Draw();
  Assert(HasText("СНАРЯЖЕНИЕ МАКСА")&&HasText("РАНГ 5 / 20")&&HasText("В ЗАБЕГЕ"),"Review loadout on arsenal entry");
  Dump(Path.Combine(Output,"arsenal-24.json"));
  game.Earned=5926;game.Eliminated=97;game.Coins=22939;
  game.Payout=game.Plan.Payout(game.Earned,true,false,1f);
  game.State=ZSRState.Victory;Draw();
  string Digits(int amount)=>amount.ToString("N0",System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
  Assert(game.Payout==4183&&HasText("+"+Digits(4183))&&HasText("Баланс  "+Digits(22939))&&
         HasText("Добыча "+Digits(5926)+" × 65%  +  332 за уровень"),"Show actual replay proceeds and settled balance");
  Assert(HasText(ZSRChronicle.After(24,0)) && HasText(ZSRChronicle.Title(24).ToUpperInvariant()),"Victory reveals chapter and level note");
  Dump(Path.Combine(Output,"replay-24.json"));
  game.State=ZSRState.Menu;Draw();
  var district=Active(host.transform).Select(o=>o.GetComponent<Text>()).Single(t=>t?.text=="ПРИГОРОДНЫЙ РУБЕЖ");
  Assert(district.fontSize<=17 && district.rectTransform.sizeDelta.x>=230,"Room for complete district name at level 24");
  Dump(Path.Combine(Output,"home-24.json"));
  game.State=ZSRState.Playing;game.Magazine=30;game.Ammo=6;Draw();
  var ammoLabel=Active(host.transform).Select(o=>o.GetComponent<Text>()).Single(t=>t?.text=="6 / 30");
  Assert(HasText("ДОБЫЧА") && ammoLabel.color.b<.5f,"Loot label and low-ammo warning at 20 percent");
  game.Ammo=30;CheckHudChanges(1,"30 / 30");
  Assert(ammoLabel.color.b==1f,"Ammo colour resets after reload");
  Console.WriteLine("REVIEW UI PASS: district title, low-ammo colour reset, level 24 replay 5926 x 65% + 332 = 4183, wallet 22939.");
  foreach(var (w,h,notch) in new[]{(390,844,25),(1080,2400,85),(1080,2640,104)}){
   Screen.width=w;Screen.height=h;Screen.safeArea=new(0,notch,w,h-notch*2);
   foreach(var state in new[]{ZSRState.Menu,ZSRState.Heroes,ZSRState.Arsenal,ZSRState.Items,ZSRState.Bonuses,ZSRState.Levels,ZSRState.Playing,ZSRState.Defeat,ZSRState.Briefing,ZSRState.Base,ZSRState.Modes,ZSRState.Journal}){
    game.State=state;Draw();
    var content=(RectTransform)Current().transform;
    var canvas=(RectTransform)host.transform.children.First();
    float units=canvas.rect.height/h;
    if(state==ZSRState.Playing)
    {
     float boundary=(844+content.anchoredPosition.y-679*content.localScale.y)/units;
     Assert(Math.Abs(boundary-game.HudTouchFloor)<.002f,"Button and gesture boundary disagree");
     Assert(Buttons().All(b=>b.navigation.mode==Navigation.Mode.None),"HUD intercepts keyboard navigation");
     CheckHudTraffic(content.localScale.x/units);
    }
    Assert(-content.anchoredPosition.y>=notch*units-.01f,"Safe Area top");
    Assert(-content.anchoredPosition.y+844*content.localScale.y<=844-notch*units+.01f,"Safe Area bottom");
    foreach(var button in Buttons()){
     var rect=(RectTransform)button.transform;float x=rect.anchoredPosition.x,y=-rect.anchoredPosition.y;
     Assert(x>=0&&y>=0&&x+rect.sizeDelta.x<=390.01f&&y+rect.sizeDelta.y<=844.01f,$"Button bounds {state} {button.gameObject.name}");
     Assert(rect.sizeDelta.x>=44&&rect.sizeDelta.y>=44,$"Target {state} {button.gameObject.name}");
    }
   }
  }
  game.UnlockedLevel=1000;
  int dialoguePages=0;
  for(int level=1;level<=1000;level++){
   if(!ZSRStory.TryBriefing(level,out var beat))continue;
   game.SelectLevel(level);game.State=ZSRState.Briefing;
   for(int speaker=0;speaker<2;speaker++){
    game.DialogueIndex=speaker;Draw();dialoguePages++;
    Assert(HasText(beat.Line(speaker)), "Complete dialogue line");
    if(level>15 && speaker==1)
    {
     Assert(Active(host.transform).Any(o=>o.GetComponent<RawImage>()?.texture?.path=="UI/chronicle"),"Story illustration");
     Dump(Path.Combine(Output,"brief-"+level+".json"));
    }
    if(level==990 && speaker==1)
     Assert(Find("ПИТАТЬ МАЯК").interactable && Find("ПИТАТЬ МЕДБЛОК").interactable,"Final branching choice");
    Assert(Active(host.transform).Any(o=>o.GetComponent<RawImage>()?.texture?.path==
       "UI/dialogue_face_"+(speaker==0?"max":"eva")), "Face matches speaker");
   }
  }
  Assert(dialoguePages==92, "Opening plus 45 scheduled scenes");
  Console.WriteLine("ART PASS: uncropped title, section and equipped weapon, continuous health meter and six fixed damage-side cases.");
  Console.WriteLine("HUD PASS: zero text writes on unchanged frames, individual field changes, countdown, rebuild and stock controls.");
  Console.WriteLine("CAMPAIGN UI PASS: off-page guards, district progress, finale victory, replay and defeat.");
  Console.WriteLine("DIALOGUE UI PASS: 92 speaker pages with matching face and complete line.");
  Console.WriteLine("ARSENAL PORTRAITS PASS: four bare model renders, four full-aspect selectors per inspection, 85x85 selectors, unchanged wallet/equipment on inspection, shared HUD artwork. Managed UI observers, not native Unity rendering.");
  Console.WriteLine("ARSENAL STATES PASS: rank lock, shortfall, available purchase, equipped state and paid upgrade refresh. Managed UI/state observers.");
  Console.WriteLine("FIELD KIT UI PASS: three rendered icons, one callback per item, 72×80 controls, ammo and high-contrast damage notice.");
  Screen.width=390;Screen.height=844;Screen.safeArea=new(0,0,390,844);
  game.State=ZSRState.Briefing;
  game.Level=1; game.DialogueIndex=0;Draw();Dump(Path.Combine(Output,"intro-max.json"));
  game.DialogueIndex=1;Draw();Dump(Path.Combine(Output,"intro-eva.json"));
  game.Level=990;Draw();Dump(Path.Combine(Output,"choice.json"));
  foreach(int level in new[]{25,115})
  {
   game.Level=level;game.ClearedLevel=level-1;game.UnlockedLevel=level+1;
   game.Earned=726;
   game.Payout=game.Earned+game.Plan.VictoryGrant(true)+game.Extra;
   game.Coins=20758+game.Payout;
   game.State=ZSRState.Victory;Draw();
   var portrait=Active(host.transform).Single(o=>o.name=="Portrait").GetComponent<RawImage>();
   Assert(portrait.texture.path=="UI/crew" && portrait.uvRect.x==(level==25?0f:.5f) &&
       !portrait.raycastTarget && HasText(game.StoryBeat.After),"Story ally introduction");
   Dump(Path.Combine(Output,"recruit-"+level+".json"));
  }
  game.UnlockedLevel=game.Level=151; game.ClearedLevel=150;
  game.Coins=20758; game.SelectedHero=1; game.Weapon=WeaponType.Rifle;
  game.GoMenu();Draw();Dump(Path.Combine(Output,"field-home.json"));
  void Atlas(string path,int quantity)
  {
   var tiles=Active(host.transform).Select(o=>o.GetComponent<RawImage>()).Where(i=>i?.texture?.path==path).ToList();
   Assert(tiles.Count==quantity && tiles.All(i=>!i.raycastTarget),"Tile count and input "+path);
   foreach(var tile in tiles)
   {
    var uv=tile.uvRect;
    var box=((RectTransform)tile.transform).sizeDelta;
    Assert(uv.x>0 && uv.y>0 && uv.x+uv.width<1 && uv.y+uv.height<1,"Atlas bounds");
    Assert(Math.Abs(uv.width*tile.texture.width*box.y/(uv.height*tile.texture.height*box.x)-1)<.001f,"Undistorted art");
   }
   Assert(tiles.Skip(path=="UI/routes"?0:1).Select(i=>(i.uvRect.x,i.uvRect.y)).Distinct().Count()==(path=="UI/routes"?8:quantity-1),"Distinct artwork");
  }
  game.sightings=127;game.foundStrain=4;
  Tap("ЖУРНАЛ");
  Assert(game.State==ZSRState.Journal && HasText("Открыто   0 / 20") && HasText("НЕИЗВЕСТНЫЙ ПРОТИВНИК"),"Legacy side sightings are not story intel");
  bool NoArt()=>!Active(host.transform).Any(o=>o.GetComponent<RawImage>()?.texture?.path is "UI/bestiary" or "UI/bosses");
  Assert(NoArt() && !HasText("Бродяга"),"Cannot inspect locked type");
  Dump(Path.Combine(Output,"guide-locked.json"));
  Tap("Боссы");Tap("Досье 20");Assert(NoArt() && !HasText("ПРАРОДИТЕЛЬ"),"Final boss hidden");
  Tap("Мутации");Tap("Досье 10");Assert(NoArt() && !HasText("ОХОТНИК"),"Mutation hidden");
  void StoryRecord(int id,int level){game.records[Expedition.StoryKey]=game.Read(Expedition.StoryKey)|(1<<id);game.records[Expedition.FoundKey(id)]=level;}
  StoryRecord(0,1);StoryRecord(4,3);StoryRecord(9,15);StoryRecord(16,5);StoryRecord(17,10);
  Draw();Tap("Заражённые");Tap("Токсичный");
  Assert(HasText("Открыто   5 / 20") && HasText("Первая встреча  •  Ур. 3"),"Known map and actual count");
  Atlas("UI/bestiary",3);
  Dump(Path.Combine(Output,"guide-partial.json"));
  Tap("Боссы");Tap("Каратель каналов");Atlas("UI/bosses",3);
  Dump(Path.Combine(Output,"guide-bosses.json"));
  Tap("Досье 19");Assert(HasText("НЕИЗВЕСТНЫЙ ПРОТИВНИК") && !HasText("ПОВЕЛИТЕЛЬ ОРДЫ"),"Locked boss has no dossier");
  for(int id=0;id<Expedition.Dossiers;id++) StoryRecord(id,id<6?new[]{1,1,2,6,3,5}[id]:id<16?50:new[]{5,10,15,1000}[id-16]);
  Draw();Tap("Заражённые");Atlas("UI/bestiary",7);
  string[] types={"Бродяга","Бегун","Токсичный","Бронированный","Громила","Ползун"};
  for(int i=0;i<types.Length;i++)
  {
   Tap(types[i]);
   Assert(HasText(types[i].ToUpperInvariant()) && HasText("ТАКТИКА"),"Type detail "+i);
   Dump(Path.Combine(Output,"type-"+i+".json"));
  }
  Tap("Боссы");Atlas("UI/bosses",5);
  for(int i=0;i<4;i++)
  {
   Tap(Expedition.BossNames[i]);Assert(HasText(Expedition.BossNames[i].ToUpperInvariant()),"Boss title");
   Dump(Path.Combine(Output,"boss-"+i+".json"));
  }
  Tap("Мутации");Atlas("UI/bestiary",11);
  for(int i=1;i<Expedition.Strains.Length;i++)
  {
   Tap(Expedition.Strains[i]);
   Assert(HasText(Expedition.Tactics[i]+".") && HasText("Открыто   20 / 20"),"Mutation detail "+i);
   Dump(Path.Combine(Output,"strain-"+i+".json"));
  }
  game.records["daily"]=Expedition.Day-3;
  game.records["room7"]=3;
  Tap("Задачи");Assert(HasText("+1000"),"Missed days increase daily offer");
  Tap("Хроника");Tap("Ворота");
  Assert(Expedition.Gates.All(HasText) && HasText("12 с") && HasText("17 с"),"Special gates with max lab");
  Tap("Базовые");
  Assert(new[]{"×2","ТЕМП","ЩИТ","HP","МАГНИТ","ДРОН"}.All(HasText) && game.State==ZSRState.Journal,"Basic gates inside journal");
  Dump(Path.Combine(Output,"gates-basic.json"));
  Tap("Особые");Assert(HasText("CRIT"),"Switch back to special gates");
  game.records.Remove("daily"); game.records.Remove("room7");
  Tap("Бестиарий");Assert(HasText("ИНКУБАТОР"),"Retain selected page");
  Tap("←");Assert(game.State==ZSRState.Menu && game.Coins==20758,"No journal charges");
  Tap("БОНУСЫ");Tap("ЕЩЁ 10 ВИДОВ ВОРОТ");Assert(game.State==ZSRState.Journal && HasText("CRIT"),"Gate shortcut");
  UnityEngine.InputSystem.Keyboard.current=new();
  UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame=true;Invoke("Update");Draw();
  UnityEngine.InputSystem.Keyboard.current=null;
  Assert(game.State==ZSRState.Bonuses,"Back goes to source");
  game.GoMenu();Draw();
  Console.WriteLine("JOURNAL PASS: 20 story portraits, empty, partial, complete, concealed identity and texture, first level, tab memory, gates, return paths.");
  Tap("РЕЖИМЫ");
  Assert(game.State==ZSRState.Modes && !HasText("ШТАБ") && !HasText("Убежище"),"Dedicated modes");
  Atlas("UI/routes",8);
  void CheckModeLabels()
  {
   var labels=Active(host.transform).Select(o=>o.GetComponent<Text>()).Where(t=>t!=null);
   Assert(labels.All(t=>t.color.a>.5f),"No invisible mode labels");
  }
  CheckModeLabels();
  Assert(HasText("∞") && HasText("ЭТАП 1/6") && HasText("150 / 1000"),"Fresh mode badges");
  Dump(Path.Combine(Output,"modes-fresh.json"));
  int[] scores={0,1968,42,2,28,41,4};
  for(int m=1;m<scores.Length;m++) game.records[Expedition.RecordKey((Route)m)]=scores[m];
  game.records["daily"]=Expedition.Day;
  game.records[Expedition.StageKey(Route.Rescue)]=3;
  game.records[Expedition.MedalKey(Route.Rescue)]=5;
  Draw(); CheckModeLabels();
  Assert(new[]{"1968 м","★  42 уб.","★  2 / 3","★  28 уб.","★  41 с","★  4 гр.","ГОТОВО"}.All(HasText),"Mode record units and daily completion");
  Dump(Path.Combine(Output,"operations-7.json"));
  Tap("Эвакуация");
  Assert(HasText("НАЧАТЬ ЭТАП  4 / 6") && HasText("Спаси 5 из 8 групп"),"Checkpoint preview");
  Dump(Path.Combine(Output,"trail-resume.json"));
  Tap("←");
  game.records.Clear();
  typeof(ZSRInterface).GetField("displayedDay",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(ui,Expedition.Day-1);
  Invoke("LateUpdate");
  Assert(!HasText("ГОТОВО") && HasText("ЭТАП 1/5"),"Open gallery refreshes after UTC date change");
  Console.WriteLine("MODES PASS: visible labels, 8 unique illustrations, fresh and completed daily, 6 scored routes with units.");
  for(int mode=0;mode<=7;mode++)
  {
   Tap(Expedition.Routes[mode]);
   if(mode!=0)
   {
    Assert(game.State==ZSRState.Modes && HasText(Expedition.Routes[mode].ToUpperInvariant()),"Read before run");
    Assert(HasText("КАК ИГРАТЬ"),"First stage rules");
    Dump(Path.Combine(Output,"route-"+mode+".json"));
    Tap(mode==1?"НАЧАТЬ ЗАБЕГ":"НАЧАТЬ ЭТАП  1 / "+Expedition.StageCount((Route)mode));
   }
   Assert(game.State==ZSRState.Playing && game.Run.route==(Route)mode,"Start selected mode");
   if(mode==0){game.GoMenu();Draw();Tap("РЕЖИМЫ");continue;}
   game.State=ZSRState.Defeat;Draw();
   Tap("РЕЖИМЫ");
   Assert(game.State==ZSRState.Modes && Find("Кампания").interactable,"Return to modes after result");
  }
  game.Run=new ExpeditionRun{route=Route.Survival,stage=0,stageReward=150,earnedMedal=true};
  game.State=ZSRState.Victory;
  game.records[Expedition.StageKey(Route.Survival)]=1;
  Draw();Dump(Path.Combine(Output,"trail-victory.json"));
  Tap("СЛЕДУЮЩИЙ ЭТАП");
  Tap("ЧАЩЕ   +100 ЗА ПОБЕДУ");Tap("ОБЫЧНЫЕ ВОЛНЫ");Tap("ЧАЩЕ   +100 ЗА ПОБЕДУ");
  Dump(Path.Combine(Output,"trail-choice.json"));
  Tap("НАЧАТЬ ЭТАП  2 / 6");
  Assert(game.Run.stage==1 && game.Run.route==Route.Survival && game.Run.horde,"Proceed to next checkpoint");
  game.Run=new ExpeditionRun();game.GoMenu();Draw();
  game.records.Clear();StoryRecord(0,1);StoryRecord(4,3);StoryRecord(1,1);StoryRecord(2,2);StoryRecord(16,5);
  Console.WriteLine("MODE NAVIGATION PASS: all seven side routes and result shortcuts.");
  Tap("БОНУСЫ");
  Assert(game.State==ZSRState.Bonuses && HasText("ВОРОТА   0 / 10"),"Gate research shortcut");
  Dump(Path.Combine(Output,"research.json"));
  var research = Buttons().Single(b=>b.gameObject.name.StartsWith("BUTTON: УЛУЧШИТЬ"));
  Assert(research.interactable,"Gate investment");
  research.onClick.Invoke();Draw();
  Assert(game.GateRank==1 && game.Coins==20758-Expedition.GateCost(0) && HasText("ВОРОТА   1 / 10"),"Gate wallet refresh");
  game.Level=15;game.State=ZSRState.Briefing;game.DialogueIndex=0;Draw();
  Tap("К ЗАБЕГУ");Assert(game.State==ZSRState.Playing,"Replay can skip dialogue");
  game.Level=151; game.Coins=20758; game.GateRank=0;
  game.GoMenu();Draw();Tap("УБЕЖИЩЕ");
  Assert(game.State==ZSRState.Base,"Home opens the shelter");
  game.ClearedLevel=24;Draw();
  var apartment=Active(host.transform).Single(o=>o.name=="Apartment");
  Assert(apartment.GetComponent<RawImage>().color.a==1f && !apartment.GetComponent<RawImage>().raycastTarget && apartment.GetComponent<ZSRApartment>().Selected==1 &&
         apartment.GetComponent<ZSRApartment>().Cleared==24 && HasText("КОМНАТА ЕВЫ"),"Apartment camera request");
  Assert(!ZSRApartmentPlan.Present(2,24) && ZSRApartmentPlan.Present(2,25) &&
         !ZSRApartmentPlan.Present(3,114) && ZSRApartmentPlan.Present(3,115),"Arrival boundaries");
  var parts=new List<float[]>();
  void Part(float x,float y,float z,float w,float h,float d,int rgb,float yaw)
     => parts.Add(new[]{x,y,z,w,h,d,rgb,yaw});
  int previousCount=0;
  foreach(int level in new[]{24,25,45,115,150,300,625,800,900,1000})
  {
   parts.Clear();
   ZSRApartmentPlan.Build(Part,level);
   Assert(parts.Count>450 && parts.Count*24<65535 && parts.Count>=previousCount,"Apartment mesh budget");
   if(level!=150 && level!=1000)Assert(parts.Count>previousCount,"Story milestone furniture");
   previousCount=parts.Count;
   if(level==24 || level==150 || level==1000)
      File.WriteAllText(Path.Combine(Output,"apartment-"+level+".json"),JsonSerializer.Serialize(parts));
  }
  File.WriteAllText(Path.Combine(Output,"apartment-plan.json"),JsonSerializer.Serialize(parts));
  foreach(bool detailed in new[]{false,true})
  for(int room=0;room<4;room++){
   var prev=ZSRApartmentPlan.Activity(room,0,detailed);
   for(int i=1;i<=3600;i++){
    var pos=ZSRApartmentPlan.Activity(room,i/60f,detailed);
    Assert(Math.Abs(pos.X-prev.X)<.022f && Math.Abs(pos.Yaw-prev.Yaw)<3 &&
      pos.Walk>=0 && pos.Walk<=1 && pos.Work>=0 && pos.Work<=1, "Apartment movement discontinuity");
    if(pos.Walk>.02f || prev.Walk>.02f)
    {
     float metres=Math.Abs(pos.X-prev.X);
     float stride=Math.Abs(pos.Stride-prev.Stride)*(.80831f*34f/30f);
     Assert(Math.Abs(stride-metres)<.00001f && pos.Work==0,"Resident cycle does not match travel");
    }
    if(detailed) {
     float u=.5f+pos.X/ZSRApartmentPlan.Width,v=.5f+pos.Z*ZSRApartmentPlan.FloorScale;
     // Clearance windows measured on Floor17, not derived from the motion.
     bool clear=room switch {
       0=>u>.419f && u<.575f && v>.465f && v<.493f,
       1=>u>.750f && u<.872f && v>.583f && v<.618f,
       2=>u>.196f && u<.312f && v>.739f && v<.768f,
       _=>u>.462f && u<.698f && v>.711f && v<.755f };
     Assert(clear,"Resident inside a wall or desk "+room+" "+u+"/"+v);
     Assert(Math.Abs(pos.Look)<18 && Math.Abs(prev.Look-pos.Look)<2 && Math.Abs(pos.Look*pos.Work)<.001f,"Gaze discontinuity");
    }
    else foreach(var part in parts)if(part[1]+part[4]>.03f && part[1]<1.9f)
      Assert(Math.Abs(pos.X-part[0])>part[3]*.5f+.31f || Math.Abs(pos.Z-part[2])>part[5]*.5f+.31f, "Resident inside furniture");
    prev=pos;
   }
  }
  Console.WriteLine($"APARTMENT: {parts.Count} solid parts; 28,800 floor-clearance and motion samples across four rooms.");
  foreach(int level in new[]{24,25,114,115,150,1000})
  {
   var occupants=Enumerable.Range(0,4).Where(r=>ZSRApartmentPlan.Present(r,level)).Select(r=>
   {
    var p=ZSRApartmentPlan.Activity(r,1.15f);
    return new {room=r,p.X,p.Z,p.Yaw,p.Stride,p.Walk,p.Work,p.Look};
   }).ToArray();
   Assert(occupants.Length==(level<25?2:level<115?3:4),"Wrong residents");
   parts.Clear();
   ZSRApartmentPlan.Keepsakes(Part,level);
   Assert(parts.Count>=10 && parts.Count<=40,"Furnished mesh budget");
   foreach(var piece in parts)
   {
    float u=.5f+piece[0]/ZSRApartmentPlan.Width;
    float v=.5f+piece[2]*ZSRApartmentPlan.FloorScale+
      (piece[1]+piece[4]*.5f)*MathF.Cos(ZSRApartmentPlan.Pitch*MathF.PI/180f)/ZSRApartmentPlan.Height;
    Assert(u>.06f && u<.95f && v>.05f && v<.92f,"Keepsake outside interior");
    Assert(piece[3]<.42f && piece[4]<.32f && piece[5]<.6f,"Oversized souvenir");
   }
   File.WriteAllText(Path.Combine(Output,"overview-"+level+".json"),JsonSerializer.Serialize(new{
    occupants,parts,ZSRApartmentPlan.Width,ZSRApartmentPlan.Height,ZSRApartmentPlan.Pitch,ZSRApartmentPlan.Partition,ZSRApartmentPlan.Divider,
    ZSRApartmentPlan.ViewWidth,ZSRApartmentPlan.ViewHeight}));
  }
  for(int room=2;room<=3;room++)
  {
   parts.Clear();
   ZSRApartmentPlan.Insignia(Part,room);
   Assert(parts.Count>=5 && parts.Count<=16 && parts.All(p=>p[2]<0 && p[4]>0),"Service gear");
   File.WriteAllText(Path.Combine(Output,"insignia-"+room+".json"),JsonSerializer.Serialize(parts));
  }
  Assert(HasText("После победы на ур. 25") && HasText("После победы на ур. 115"),"Locked crew");
  Assert(!Buttons().Any(b=>b.gameObject.name.Contains("БЕСЕДЫ С")),"No locked conversations");
  Assert(!Find("МЕДПУНКТ").interactable && !Find("МАСТЕРСКАЯ").interactable && Find("Оружие").interactable,"Room locks must not lock equipment");
  CheckLoftTargets();
  Dump(Path.Combine(Output,"loft-locked.json"));
  game.ClearedLevel=25;Draw();
  Assert(HasText("Аптечка лечит на 10 HP больше") && HasText("После победы на ур. 115"),"Medic unlock");
  Assert(Find("МЕДПУНКТ").interactable && !Find("МАСТЕРСКАЯ").interactable,"Only Lida present");
  Dump(Path.Combine(Output,"loft-medic.json"));
  game.ClearedLevel=114;Draw();Assert(!Find("МАСТЕРСКАЯ").interactable,"Mechanic still away");
  game.ClearedLevel=115;Draw();Assert(Find("МАСТЕРСКАЯ").interactable,"Arrival opens workshop");
  game.ClearedLevel=25;Draw();
  Tap("БЕСЕДЫ С ЛИДОЙ");
  Assert(HasText("НА ДРУГОМ КОНЦЕ") && !Find("‹").interactable && !Find("›").interactable,"Only the first conversation");
  Dump(Path.Combine(Output,"medic-story.json"));Tap("В КВАРТИРУ");
  game.ClearedLevel=150;Draw();
  Assert(HasText("Скидка 10% на модули оружия"),"Mechanic unlock");
  CheckLoftTargets();
  Tap("МАКС"); Assert(game.SelectedHero==0 && Find("КОМНАТА МАКСА").interactable,"Max takes the map");
  game.records["room1"]=2;
  Tap("ЕВА"); Assert(game.SelectedHero==1 && HasText("130 HP") && HasText("110 HP"),"Eva takes the map and HP reflects clinic rank");
  game.records.Remove("room1");Draw();
  Dump(Path.Combine(Output,"loft-full.json"));
  game.ClearedLevel=1000; Draw();Dump(Path.Combine(Output,"loft-final.json"));
  Tap("БЕСЕДЫ С СЕМЁНОМ");
  Assert(HasText("В ОТКРЫТОЙ ВОДЕ") && !Find("›").interactable,"Legacy last memory");
  Tap("‹");Assert(HasText("ДВА КОРОТКИХ"),"Conversation paging");
  Tap("›"); Tap("←");
  game.ClearedLevel=150; Draw();
  Tap("БЕСЕДЫ С СЕМЁНОМ");
  Assert(HasText("ЛИШНИЙ ХОД") && !Find("›").interactable,"Only earned conversations after profile switch");
  Dump(Path.Combine(Output,"mechanic-story.json"));Tap("В КВАРТИРУ");
  Console.WriteLine("EXCHANGES PASS: 24/25/114/115/150/1000, portraits, locked access, previous/next, old saves and return to apartment.");
  Tap("МАСТЕРСКАЯ");Assert(HasText("ПРИМЕРКА"),"Workshop from apartment");Tap("←");
  Tap("РАЦИЯ  •  ЖУРНАЛ");
  Assert(HasText("ПУТЕВЫЕ ЗАПИСКИ") && HasText(ZSRChronicle.After(150,0)) && !Find("›").interactable,"Latest cleared page");
  Dump(Path.Combine(Output,"notes.json"));
  Tap("‹"); Assert(HasText(ZSRChronicle.After(141,0)),"Previous five entries");
  Tap("К ПОСЛЕДНЕЙ"); Tap("ГЛАВЫ");
  Assert(HasText("Записи главы   50 / 100") && !HasText(Expedition.Journal[2]),"Readable partial chapter without spoilers");
  Dump(Path.Combine(Output,"story-chapter.json"));
  Tap("›");Assert(!Find("ЧИТАТЬ").interactable && HasText("Первая запись откроется после уровня 201."),"Future chapter stays locked");
  Tap("‹");Tap("ЧИТАТЬ");
  Assert(HasText(ZSRChronicle.After(101,0)),"Read chapter from start");
  Tap("К ПОСЛЕДНЕЙ"); game.ClearedLevel=149; Draw();
  Assert(HasText(ZSRChronicle.After(149,0)) && !HasText(ZSRChronicle.After(150,0)),"Uncleared entries hidden");
  game.ClearedLevel=1000; Draw(); Tap("К ПОСЛЕДНЕЙ");
  Assert(HasText(ZSRChronicle.After(1000,0)) && !Find("›").interactable,"Last entry from migrated save");
  game.ClearedLevel=0; Draw(); Assert(!Find("ЧИТАТЬ").interactable,"No records before first victory");
  game.ClearedLevel=150;Tap("←");Assert(game.State==ZSRState.Base,"Radio returns to room");
  File.WriteAllLines(Path.Combine(Output,"chronicle-entries.jsonl"),Enumerable.Range(1,1000)
   .SelectMany(level=>Enumerable.Range(0,level>990?3:1).Select(choice=>JsonSerializer.Serialize(new{level,choice,
     title=ZSRChronicle.Title(level).ToUpperInvariant(),entry=ZSRChronicle.After(level,choice)}))));
  Console.WriteLine("NOTES PASS: replay result, latest victory, chapter start, partial page, migrated ending and first launch");
  Tap("МЕДПУНКТ");Assert(game.State==ZSRState.Items,"Medical supplies");
  game.SelectedHero=0;game.GoMenu();Draw();Tap("УБЕЖИЩЕ");Tap("КОМНАТА МАКСА");
  Assert(game.State==ZSRState.Heroes,"Resident selection");
  game.SelectedHero=1;game.GoMenu();Draw();Tap("УБЕЖИЩЕ");Tap("Комнаты");Tap("←");
  Tap("В ЗАБЕГ");
  Assert(game.State==ZSRState.Playing && game.Run.route==Route.Campaign,"Direct launch without construction");
  game.GoArsenal();Draw();
  Tap("МОДУЛИ  0/8");Tap("Магазин");
  Assert(HasText("Магазин   30  →  38 патр.") && game.ModMask==0 && game.Coins==20758,"No charge for preview");
  Tap("←");
  Assert(game.State==ZSRState.Arsenal,"Back to arsenal");
  game.GoMenu();Draw();Tap("УБЕЖИЩЕ");
  void SaveOperation(int id)=>Dump(Path.Combine(Output,"operations-"+id+".json"));
  SaveOperation(8);Tap("Набор");SaveOperation(0);
  game.ModMask=3;Tap("Оружие");Tap("Глушитель");SaveOperation(1);
  Assert(HasText("ПРИМЕРКА") && HasText("Семён уже вычел 10% из цены"),"Workshop preview");
  foreach(WeaponType gun in Enum.GetValues<WeaponType>())
  {
   game.Weapon=gun;game.ModMask=255;Draw();
   var layers=Active(host.transform).Where(o=>o.name=="Workbench layer").ToList();
   Assert(layers.Count==9 && layers.All(o=>!o.GetComponent<RawImage>().raycastTarget),"All layers visible and pass input");
   Dump(Path.Combine(Output,"bench-"+gun+".json"));
  }
  game.Weapon=WeaponType.Rifle;game.ModMask=0;
  Tap("←");Tap("Комнаты");
  Assert(!Buttons().Any(b=>b.gameObject.name=="BUTTON: Опции"),"No old preferences tab");
  Tap("Журнал");Tap("Хроника");Tap("ГЛАВЫ");SaveOperation(2);
  Tap("Задачи");SaveOperation(3);Tap("Бестиарий");Tap("Токсичный");SaveOperation(4);
  Tap("Ворота");SaveOperation(5);Tap("←");
  Assert(Find("В КВАРТИРУ").interactable,"Return to shelter tools");
  Tap("Набор");
  for(int id=3;id<=12;id++)
   Assert(Active(host.transform).Any(o=>o.GetComponent<RawImage>()?.texture?.path=="UI/tool_"+id),"Tool art "+id);
  for(int id=3;id<=12;id++)
  {
   int slot=id%3;
   game.Run.slots[slot]=id;
   game.Run.radio=5;game.Run.radioTime=2;game.Run.eventKind=5;game.Run.eventTime=2;
   game.State=ZSRState.Playing;Draw();
   Assert(Active(host.transform).Any(o=>o.GetComponent<RawImage>()?.texture?.path=="UI/tool_"+id),"Equipped HUD art "+id);
   Assert(HasText("СПАСЕНИЕ СПРАВА   2 с"),"Visible event direction");
   var speaker=game.SelectedHero==0 ? "eva" : "max";
   Assert(Active(host.transform).Any(o=>o.GetComponent<RawImage>()?.texture?.path=="UI/dialogue_face_"+speaker)
       && HasText(Expedition.PartnerCall(game.SelectedHero,5)),"Partner portrait and full subtitle");
  }
  // Demonstration states for the offline UI renderer. No player saves are read or written.
  game.Magazine=30;game.Ammo=24;game.Medkits=3;game.Grenades=2;game.Drones=1;
  game.Hero.Health=98;game.Hero.MaxHealth=112;game.Hero.IsUsingItem=false;
  game.CurrentNotice="";game.DamageFlash=0;game.AcidThreat=false;game.BossAlive=false;
  game.DroneSeconds=0;game.DamageSeconds=game.RapidSeconds=0;
  game.IsReloading=false;game.Pace=ZSRPace.Run;game.PaceRecharge=0;game.StrikeSeconds=0;
  game.Run=new ExpeditionRun(); game.Level=467;game.Elapsed=3;game.CurrentNotice="";
  game.State=ZSRState.Playing;game.BossAlive=false;game.AcidThreat=false;
  Draw();Invoke("UpdateHUD",game);
  Assert(HasText(ZSRStory.Partner(467,0)),"Story caption missing");
  Dump(Path.Combine(Output,"signal.json"));
  game.Run.radio=0;game.Run.radioTime=2;Invoke("UpdateHUD",game);
  Assert(HasText(Expedition.PartnerCall(game.SelectedHero,0)) && !HasText(ZSRStory.Partner(467,0)),"Radio must preempt captions");
  game.Run=new ExpeditionRun{route=Route.Night};Invoke("UpdateHUD",game);
  Assert(!HasText(ZSRStory.Partner(467,0)),"No side-mode captions");
  game.Earned=462;game.Elapsed=24;game.Progress=1f/3;
  game.Run=new ExpeditionRun{charge=72,gap=19,streak=4,route=Route.Rescue,radioTime=2,radio=5,
   eventKind=5,eventTime=.7f,eventX=2.45f,rescued=1};
  game.Run.slots[2]=8;
  Draw();Dump(Path.Combine(Output,"field-rescue.json"));
  CheckHudChanges(0,"СПАСЕНИЕ СПРАВА   1 с");
  game.Run.charge=100;CheckHudChanges(1,"ФОКУС 100%");
  Assert(Find("НАВЫК").interactable,"Skill unlocked on charge");
  int calls=game.SkillCalls;
  Find("НАВЫК").onClick.Invoke();
  Assert(game.SkillCalls==calls+1,"One skill tap must invoke exactly one callback");
  game.Run.gap=7;CheckHudChanges(1,"ОРДА  7 м    •    СЕРИЯ  4    •    48 с");
  game.Earned=840;game.SelectedHero=0;game.Hero.MaxHealth=132;game.Hero.Health=119;
  game.Run=new ExpeditionRun{route=Route.Campaign,charge=100,gap=7,streak=9,
   radio=0,radioTime=2,eventKind=0,eventX=2.45f,eventTime=.7f};
  game.Run.slots[1]=7;
  game.Run.eventDepth=9.6f;
  Draw();Dump(Path.Combine(Output,"field-breach.json"));
  CheckHudChanges(0,"ОБВАЛ СПРАВА   10 м");
  game.Run.eventKind=-1;game.Run.eventTime=game.Run.eventDepth=0;
  game.Run.linkTime=8.9f;
  CheckHudChanges(1,"ДРУГОЙ БОНУС  +25 МОНЕТ   9 с");
  game.Run.lastGate=(int)BonusKind.Shield;
  game.Run.Offer(BonusKind.Shield,BonusKind.Magnet);
  CheckHudChanges(1,"← ПОВТОР    9 с    ПОДБОР →");
  game.Run.Offer(BonusKind.Heal,BonusKind.Triple);
  CheckHudChanges(1,"← ОТРЫВ    9 с    УРОН →");
  Dump(Path.Combine(Output,"field-offer.json"));
  game.Run.hasOffer=false;
  CheckHudChanges(1,"ДРУГОЙ БОНУС  +25 МОНЕТ   9 с");
  game.Run.LinkGate(BonusKind.Magnet,false);
  game.Run.powers[(int)Power.Ice]=7f;
  CheckHudChanges(1,"ПОДБОР +50%   4 с    ICE 7с");
  CheckHudChanges(0,"ПОДБОР +50%   4 с    ICE 7с");
  Dump(Path.Combine(Output,"field-link.json"));
  game.Run.eventKind=0;game.Run.eventDepth=9;game.Run.eventTime=1;
  CheckHudChanges(1,"ОБВАЛ СПРАВА   9 м");
  game.SelectedHero=1;game.Hero.MaxHealth=game.Hero.Health=112;
  game.Level=150;game.Run=new ExpeditionRun{route=Route.Hunt,charge=0,gap=16,streak=11,special=3,bosses=1};
  game.Run.powers[1]=7;game.Run.powers[4]=3;
  game.Earned=1420;game.Elapsed=95;game.Progress=95f/150;game.BossAlive=true;game.DroneSeconds=8;
  Draw();Dump(Path.Combine(Output,"field-boss.json"));
  game.Run.powers[8]=15;CheckHudChanges(1,"ICE 3с    ∞ 7с   +1");
  game.Run.powers[8]=12;CheckHudChanges(0,"ICE 3с    ∞ 7с   +1");
  game.Run.route=Route.Daily;game.Run.day=2;game.Run.best=4;game.Elapsed=42;
  Array.Clear(game.Run.powers,0,10);Draw();
  Assert(HasText("ЛУЧШАЯ СЕРИЯ  4 / 6"),"Daily challenge counter");
  var pages=new List<(ZSRState state,int section,int detail)>();
  void Observe(ZSRGame g,int section,int detail)=>pages.Add((g.State,section,detail));
  ZSRInterface.ReviewFrame+=Observe;
  game.GoMenu();Invoke("LateUpdate");
  Assert(pages.Count==0,"Capture must wait for opening transition");
  Invoke("AnimatePage",.3f);Invoke("LateUpdate");
  game.Run.route=Route.Rescue;game.Run.eventKind=5;game.Run.eventTime=1.2f;
  game.BossAlive=false;game.State=ZSRState.Playing;Invoke("LateUpdate");
  game.BossAlive=true;Invoke("LateUpdate");
  ZSRInterface.ReviewFrame-=Observe;
  Assert(pages.Count==3 && pages[0].state==ZSRState.Menu && pages[1]==(ZSRState.Playing,6,6) &&
      pages[2]==(ZSRState.Playing,6,11),"Capture tags for settled menu, moving zone and boss");
  Console.WriteLine("REVIEW TAGS PASS: transition suppressed, menu, rescue and boss observed. No native image capture.");
  game.State=ZSRState.Levels;game.Run=new ExpeditionRun();game.Level=151;
  Draw();Dump(Path.Combine(Output,"campaign-stars.json"));
  Console.WriteLine("FIELD HUD PASS: safe touch floor, keyboard isolation, live charge, timer, radio, warning priority, daily count, two soonest powers and overflow.");
  CheckLessons();
  CheckAdsOffline();
#if ZSR_AD_TEST
  CheckAds();
#endif
#if !ZSR_AD_TEST || ZSR_PLAY_DEMO
  game.GoMenu();Draw();
  Dump(Path.Combine(Output,"preview-home.json"));
  Tap("?"); Dump(Path.Combine(Output,"preview-training.json"));
  Tap("ЗАКРЫТЬ");Tap("ДЕМО РЕКЛАМЫ");
  Dump(Path.Combine(Output,"preview-demo.json"));
  int wallet=game.Coins;
  Tap("ПОДАРОК");Dump(Path.Combine(Output,"preview-gift.json"));Tap("РЕКЛАМА   +100");Tap("ДОСМОТРЕТЬ");
  Tap("ПРОДОЛЖИТЬ ЗА РЕКЛАМУ");Tap("ПРОДОЛЖИТЬ ЗА РЕКЛАМУ");Tap("ДОСМОТРЕТЬ");Tap("К СПИСКУ");
  Tap("УДВОИТЬ МОНЕТЫ");Tap("РЕКЛАМА   ×2   +500");Tap("ДОСМОТРЕТЬ");
  Tap("МЕЖДУ УРОВНЯМИ");Tap("ЗАКРЫТЬ");Tap("БАННЕР");Tap("К СПИСКУ");
  Assert(game.Coins==wallet && HasText("Монеты  +600"),"Demo leaked balance");
  Tap("В МЕНЮ");
  Tap("ДЕМО РЕКЛАМЫ");Tap("ПОДАРОК");Tap("РЕКЛАМА   +100");Tap("К СПИСКУ");
  Assert(HasText("Монеты  +0") && game.Coins==wallet,"Demo reset and skip");Tap("В МЕНЮ");
  Tap("?");Tap("ПРОЙТИ С УРОВНЯ 1");Assert(game.Training,"Training entry");
  Tap("ВЕРНУТЬ ПРОФИЛЬ");Assert(!game.Training,"Training exit");
  Console.WriteLine("DEMO PASS: training entry, 5 previews, simulated +600 and unchanged wallet.");
#endif
  CheckSettings();
  CheckLanguages();
  CheckRadio();
  Console.WriteLine("OPERATIONS PASS: campaign shortcut, shelter, two crew arrivals, previews and back to arsenal, 4 layered weapon cards, dedicated modes and journal, gate reference.");
  Console.WriteLine("UI PASS: 36 portrait layouts and 44×44 minimum design-space inputs, all 40 pages with 25 entries, level 1000, rank locks, bold button font, manual dialogue with face portraits and replay callback.");
 }

 static void CheckLessons()
 {
  game.Run=new ExpeditionRun(); game.GoMenu();
  game.ClearedLevel=0; game.Level=game.UnlockedLevel=1; game.Weapon=WeaponType.Pistol;
  game.Coins=2200; game.ModMask=0; game.BossAlive=game.AcidThreat=false;
  game.CurrentNoticePriority=ZSRNoticePriority.Status;game.CurrentNotice="";
  game.Hero.PositionX=0;game.Hero.Health=game.Hero.MaxHealth;game.Run.gap=game.Run.MaxGap;
  game.DamageFlash=0;game.SelectedHero=0;game.Eliminated=11;game.Ammo=game.Magazine=12;
  game.records["lessons"]=0;
  Draw();Dump(Path.Combine(Output,"intro-home.json"));
  Tap("ПРОПУСТИТЬ");Draw();Assert(game.Lessons==-1 && !HasText("ВЫБРАТЬ ГЕРОЯ"),"Global skip");
  Tap("?");Tap("ПОДСКАЗКИ СНАЧАЛА");Tap("ВЫБРАТЬ ГЕРОЯ");Tap("ЕВА");
  Assert(game.State==ZSRState.Heroes && game.SelectedHero==1,"Choose hero before playing");
  game.GoMenu();Draw();Tap("К УРОВНЮ");Assert(game.Level==1 && game.Lessons==5,"First level");
  // The shim has no game scene. Start at the first page of the real UI.
  game.State=ZSRState.Briefing;game.DialogueIndex=0;
  Draw();Tap("ДАЛЕЕ  ›");Tap("УПРАВЛЕНИЕ");
  Assert(game.State==ZSRState.Briefing && game.DialogueIndex==1,"No timer behind controls");
  Dump(Path.Combine(Output,"intro-controls.json"));
  game.Elapsed=.25f;Tap("НАЧАТЬ ЗАБЕГ");
  Assert(game.Lessons==7 && game.IsRunning,"Combined flags saved");
  Invoke("UpdateHUD",game);
  bool Coaching()=>Active(host.transform).Any(o=>o.name=="Field lesson panel");
  Assert(Coaching(),"First run hint missing");
  game.Hero.PositionX=.65f;game.Elapsed=2.2f;Invoke("UpdateHUD",game);
  Assert(HasText("Держись напротив цели. Герой стреляет сам."),"Steering acknowledgement");
  game.Run.radio=0;game.Run.radioTime=1;Invoke("UpdateHUD",game); Assert(!Coaching(),"Radio and coach overlap");
  game.Run.radioTime=0;game.Elapsed=7.1f;game.AcidThreat=true;Invoke("UpdateHUD",game);
  Assert(!Coaching(),"Threat wins over coach");
  game.AcidThreat=false;game.Elapsed=10;Invoke("UpdateHUD",game);Assert(Coaching(),"Return after danger");
  game.Elapsed=12;Invoke("UpdateHUD",game);Assert(!Coaching(),"Finite lesson");
  game.Earned=160;game.Payout=game.Plan.Payout(game.Earned,true,true,1);game.Coins+=game.Payout; game.replayAtStart=false;
  game.SetWeaponRank(WeaponType.Pistol,1);
  game.State=ZSRState.Victory;game.ClearedLevel=1;game.UnlockedLevel=2;
  Draw();Dump(Path.Combine(Output,"intro-victory.json"));
  var nodes=Active(host.transform).ToList();
  int overlay=nodes.FindIndex(o=>o.name=="pause scrim");
  Assert(overlay>=0 && nodes.IndexOf(Find("В АРСЕНАЛ").gameObject)>overlay,"Coach behind modal scrim");
  game.GoMenu();game.Level=2;Draw();Tap("В АРСЕНАЛ");
  Assert(game.State==ZSRState.Arsenal,"Resume upgrade from home");
  int wallet=game.Coins,cost=game.UpgradeCost;
  Tap("УЛУЧШИТЬ  ● "+cost);
  Assert(game.WeaponLevel==2 && game.Coins==wallet-cost && (game.Lessons&8)!=0,"One paid upgrade");
  Dump(Path.Combine(Output,"intro-rank.json"));
  game.GoMenu();Draw();Tap("УРОВЕНЬ 2");
  Assert(game.Level==2 && game.IsRunning,"Continue to level two");
  game.State=ZSRState.Victory;game.ClearedLevel=2;game.UnlockedLevel=3;Draw();Tap("В УБЕЖИЩЕ");
  Assert(game.State==ZSRState.Base,"Apartment invitation");Dump(Path.Combine(Output,"intro-flat.json"));
  game.GoMenu();Draw();Assert(!HasText("В УБЕЖИЩЕ"),"Resume after visiting apartment");
  Tap("УРОВЕНЬ 3");Assert(game.Level==3 && game.IsRunning,"Continue to level three");
  game.State=ZSRState.Victory;game.ClearedLevel=3;game.UnlockedLevel=4;Draw();Tap("К РЕЖИМАМ");
  Assert(game.State==ZSRState.Modes && (game.Lessons&2048)!=0,"Modes and completion");
  game.GoMenu();Draw();Assert(!HasText("К РЕЖИМАМ"),"No repeat after finish");
  game.ClearedLevel=1;game.Level=game.UnlockedLevel=2;game.SetWeaponRank(WeaponType.Pistol,1);
  game.Coins=0;game.SaveLessons(7);Draw();Assert(HasText("УРОВЕНЬ 2"),"No upgrade trap");
  game.Coins=20758;Draw();Tap("ПРОПУСТИТЬ");game.ClearedLevel=2;Draw();
  Assert(game.Lessons<0 && !HasText("В УБЕЖИЩЕ"),"Skip all future invitations");
  Tap("?");Tap("ПОДСКАЗКИ СНАЧАЛА");Assert(game.Lessons==0,"Opt in");
  game.replayAtStart=null;game.records.Remove("lessons");game.ClearedLevel=150;game.Level=game.UnlockedLevel=151;
  game.Weapon=WeaponType.Rifle;game.SelectedHero=1;Draw();
  Assert(!HasText("К РЕЖИМАМ"),"Legacy profile");
  Tap("УБЕЖИЩЕ");
  GameObject View()=>Active(host.transform).Single(o=>o.name=="Apartment");
  Tap("УРОВНИ");Assert(game.State==ZSRState.Levels,"Open level selection from map");
  game.GoMenu();Draw();Tap("УБЕЖИЩЕ");
  var initial=View();
  Tap("Комнаты");CheckLoftTargets();
  Tap("В КВАРТИРУ");Assert(ReferenceEquals(initial,View()),"Apartment reset on return");
  Tap("Комнаты");
  foreach(string label in Expedition.Rooms){Tap(label);Assert(ReferenceEquals(initial,View()),"Room camera reset");}
  Dump(Path.Combine(Output,"intro-map.json"));
  Console.WriteLine("FLOOR 17 PASS: portrait switch, HP with clinic upgrade, map to levels, input bounds and separation, same view on return and all 8 stations.");
  game.ModMask=255;game.ClearedLevel=649;game.UnlockedLevel=650;Tap("Оружие");Tap("Магазин");
  Dump(Path.Combine(Output,"intro-workshop.json"));
  int before=game.Coins;
  var install=Buttons().Single(b=>b.gameObject.name.StartsWith("BUTTON: УЛУЧШИТЬ  ● "));
  install.onClick.Invoke();install.onClick.Invoke();Draw();
  Assert(Expedition.Tier(game.Modules(WeaponType.Rifle),1)==2 && game.Coins==before-4590,"One exact upgrade");
  game.records.Remove("mods"+(int)WeaponType.Rifle);
  game.ModMask=0;game.Weapon=WeaponType.Pistol;game.GoArsenal();Draw();
  Tap("АВТОМАТ");Tap("МОДУЛИ  0/8");Tap("Прицел");
  var attach=Buttons().Single(b=>b.gameObject.name.StartsWith("BUTTON: УСТАНОВИТЬ"));
  attach.onClick.Invoke();Draw();
  Assert(game.Modules(WeaponType.Rifle)==1 && game.ModMask==0 && game.Weapon==WeaponType.Pistol,"Inspection changed active weapon");
  Tap("←");Assert(HasText("МОДУЛИ  1/8") && game.State==ZSRState.Arsenal,"Inspection lost after workshop");
  game.records.Remove("mods"+(int)WeaponType.Rifle);
  game.Coins=20758;game.Weapon=WeaponType.Rifle;game.GoMenu();Draw();
  Console.WriteLine("GUIDE PASS: first level, manual controls, steering, threat/radio priority, scrim order, hero choice, victory, paid upgrade, budget, apartment, modes, opt out/in, veteran, eight station taps reuse apartment.");
 }

 static void OpenLanguages(){
  Tap("НАСТРОЙКИ");
  Tap(ZSRLocale.Text("Язык")+"  •  "+ZSRLocale.Name);
 }

 static void CheckSettings(){
  game.GoMenu();game.SaveLessons(2048);Draw();Tap("НАСТРОЙКИ");
  Assert(HasText("ВЕРНУТЬ ПОДСКАЗКИ"),"Completed tutorial should offer to restore hints");
  Tap("В МЕНЮ");game.SaveLessons(4);
  game.records["hero0"]=10;game.records["hero1"]=9;
  int level=game.Level, coins=game.Coins, saves=game.progressStore.calls;
  Draw();Tap("НАСТРОЙКИ");CheckLoftTargets();
  Dump(Path.Combine(Output,"operations-6.json"));
  Assert(!Find("Ева   •   Нужно 10 побед").interactable,"Locked outfit");
  Tap("Макс   •   Стандартный");Tap("Экономия");Tap("ГОЛОСА  •  ВКЛ.");
  Assert(game.Read("skin0")==1 && game.Read("muteVoice")==1 && game.Read("quality")==1 &&
    game.qualityChanges==1 && game.progressStore.calls==saves+3,"Menu settings were not saved");
  Tap("ПРОПУСТИТЬ ОБУЧЕНИЕ");Tap("В МЕНЮ");Tap("НАСТРОЙКИ");
  Assert(game.Lessons==-1 && HasText("ГОЛОСА  •  ВЫКЛ."),"Reopened preferences");
  Dump(Path.Combine(Output,"settings-muted.json"));
  Tap("ВЕРНУТЬ ПОДСКАЗКИ");Tap("ГОЛОСА  •  ВЫКЛ.");Tap("Авто");
  Assert(game.Read("quality")==0 && game.Read("muteVoice")==0 && game.Lessons==0 &&
     game.Level==level && game.Coins==coins,"Reset hints without changing the campaign");
  Tap("Язык  •  Русский");CheckLoftTargets();
  UnityEngine.InputSystem.Keyboard.current=new();
  UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame=true;
  Invoke("Update");Draw();Assert(HasText("НАСТРОЙКИ"),"Back to settings");
  Invoke("Update");Draw();Assert(Find("УБЕЖИЩЕ").interactable,"Back to home");
  UnityEngine.InputSystem.Keyboard.current=null;
  game.State=ZSRState.Playing;game.Setting("quality",2);
  Assert(game.Read("quality")==0,"Settings must stay locked during a run");
  foreach(string key in new[]{"lessons","skin0","hero0","hero1","muteVoice","quality"})game.records.Remove(key);
  game.GoMenu();Draw();
  Console.WriteLine("SETTINGS PASS: real menu-only write guard and save calls, voice toggle, quality callback, outfit gates, skip/restore hints, nested Escape, wallet and level unchanged.");
 }

 static void CheckLanguages()
 {
  Assert(ZSRLocale.Resolve("pt","ru","DE")=="pt" && ZSRLocale.Resolve("","en","br")=="pt" &&
      ZSRLocale.Resolve("","fr","CA")=="fr" && ZSRLocale.Resolve("","de-CH","")=="de" &&
      ZSRLocale.Resolve("xx","en","RU")=="ru" && ZSRLocale.Resolve("","en","MX")=="es" &&
      ZSRLocale.Resolve("","zh","CN")=="en" && ZSRLocale.Resolve("","es","AT")=="de","Locale priorities");
  game.Run=new ExpeditionRun(); game.GoMenu();game.ClearedLevel=150;game.Level=151;
  game.UnlockedLevel=151; game.BossAlive=false; game.AcidThreat=false;
  Draw(); OpenLanguages(); Dump(Path.Combine(Output,"locale-picker.json"));
  var sources=new HashSet<string>();
  foreach(string path in Directory.EnumerateFiles(Output,"*.json")){
   if(Path.GetFileName(path).StartsWith("locale-"))continue;
   using var layout=JsonDocument.Parse(File.ReadAllText(path));
   if(layout.RootElement.ValueKind!=JsonValueKind.Object || !layout.RootElement.TryGetProperty("items",out var items))continue;
   foreach(var item in items.EnumerateArray())
    if(item.GetProperty("kind").GetString()=="text")sources.Add(item.GetProperty("text").GetString());
  }
  for(int n=1;n<ZSRLocale.Codes.Length;n++){
   if(n!=1) OpenLanguages();
   Tap(ZSRLocale.Names[n]);
   Assert(HasText(ZSRLocale.Text("НАСТРОЙКИ")),"Language selection returns to settings");
   Dump(Path.Combine(Output,"locale-"+ZSRLocale.Codes[n]+"-options.json"));
   Tap("В МЕНЮ");
   string code=ZSRLocale.Codes[n];
   Assert(ZSRLocale.Code==code && !ZSRLocale.Automatic && !ZSRLocale.Refresh() &&
      HasText(new[]{"","CONTINUE","CONTINUAR","CONTINUAR","CONTINUER","WEITER"}[n]),"Language menu "+code);
   Dump(Path.Combine(Output,"locale-"+code+".json"));
   game.GoBonuses();Draw();
   Dump(Path.Combine(Output,"locale-"+code+"-gates.json"));
   game.GoMenu();Draw();
   Tap("УБЕЖИЩЕ");Dump(Path.Combine(Output,"locale-"+code+"-loft.json"));
   Tap("Комнаты");Dump(Path.Combine(Output,"locale-"+code+"-rooms.json"));
   game.GoMenu();Draw();
   if (code=="fr")
   {
    Tap("НАСТРОЙКИ");
    Dump(Path.Combine(Output,"locale-fr-options.json"));
    Tap(ZSRLocale.Text("Язык")+"  •  "+ZSRLocale.Name);Tap("ЗАКРЫТЬ");
    Assert(game.State==ZSRState.Menu && HasText("Français")==false && HasText("Langue  •  Français"),
        "Restore the options page after closing language selection");
    Tap("В МЕНЮ");
   }
   var missing=new HashSet<string>();
   void Check(string source){
    string translated=ZSRLocale.Text(source);
    if(translated!=null && translated.Replace("Русский","").Any(c=>c>=0x400 && c<=0x4FF))missing.Add(translated);
   }
   foreach(string s in sources)Check(s);
   File.WriteAllText(Path.Combine(Output,"locale-"+code+".map"),
      JsonSerializer.Serialize(sources.Where(s=>!string.IsNullOrEmpty(s)).ToDictionary(s=>s,ZSRLocale.Text)));
   for(int level=1;level<=1000;level++){
    Check(ZSRChronicle.Title(level));
    for(int path=0;path<=2;path++){
     Check(ZSRChronicle.After(level,path)); Check(ZSRStory.Partner(level,path));
    }
    if(ZSRStory.TryBriefing(level,out var beat)){
     Check(beat.Title.ToUpperInvariant()); Check(beat.Max); Check(beat.Eva); Check(beat.After);
    }
   }
   foreach(bool doctor in new[]{true,false})
    for(int path=0;path<=2;path++)
     for(int i=0;i<ZSRChronicle.MemoryCount(doctor,1000);i++){
      var memory=ZSRChronicle.Conversation(doctor,i,1000,path);
      Check(memory.Title.ToUpperInvariant()); Check(memory.Voice); Check(memory.Reply);
     }
   Check(ZSRStory.Epilogue);
   Assert(missing.Count==0,"Untranslated "+code+": "+string.Join(" | ",missing.Take(4)));
  }
  game.State=ZSRState.Playing;game.Elapsed=3f;Draw();
  var tick=Method("UpdateHUD").CreateDelegate<Action<ZSRGame>>(ui);
  tick(game);
  int loads=Resources.LanguageLoads;
  Text.Writes=0;game.AcidReads=0;
  long before=GC.GetAllocatedBytesForCurrentThread();
  for(int frame=0;frame<120;frame++)tick(game);
  long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
  Assert(game.AcidReads==120 && Text.Writes==0 && loads==Resources.LanguageLoads && bytes==0,
      $"Localized steady HUD: {game.AcidReads} scans, {Text.Writes} writes, {bytes} bytes");
  game.BossAlive=true;
  game.Strike=new ZSRBossStrike(true,4.2f);game.StrikeSeconds=.43f;
  game.Hero.PositionX=4.2f;tick(game);
  Assert(HasText(ZSRLocale.Text("ПРИЦЕЛЬНЫЙ УДАР  •  ← ВЛЕВО")),"Translated strike");
  game.StrikeSeconds=0; game.Hero.PositionX=0; game.AcidThreat=true; tick(game);
  string title="БОСС  •  "+Expedition.BossNames[game.Run.BossKind(game.Level)].ToUpperInvariant();
  Assert(HasText(ZSRLocale.Text(title)) && HasText(ZSRLocale.Text("ТОКСИН — СМЕНИ ПОЛОСУ")),
      "Localized boss title must survive a strike ending during an acid warning");
  game.AcidThreat=false;game.BossAlive=false;
  game.GoMenu();Draw();OpenLanguages();Tap("Авто");Tap("В МЕНЮ");
  Assert(ZSRLocale.Automatic && ZSRLocale.Code=="ru" && game.ClearedLevel==150,"Auto and progress");
  PlayerPrefs.SetString("zsr_language_v1","bad");
  Application.systemLanguage=SystemLanguage.Spanish;
  game.State=ZSRState.Playing;Invoke("OnApplicationFocus",true);Invoke("LateUpdate");
  Assert(ZSRLocale.Code=="ru","Do not switch sign languages mid-run");
  game.GoMenu();Invoke("LateUpdate");
  Assert(ZSRLocale.Code=="es","Apply new region after returning to menu");
  ZSRLocale.Select("de");Resources.Missing="Languages/es";ZSRLocale.Select("es");
  Assert(ZSRLocale.Code=="en","Missing translation fallback");
  Resources.Missing=null;Application.systemLanguage=SystemLanguage.Russian;ZSRLocale.Select("");
  Console.WriteLine($"LANGUAGES PASS: 6 choices, region and override, missing table, deferred switch, {sources.Count} UI strings, 1000 levels across 3 paths per language.");
  Console.WriteLine("LOCALIZED HUD PASS: 120 steady frames, 120 threat checks, no text writes, resource reads or managed allocations in UpdateHUD.");
 }

 static void CheckRadio()
 {
  var root=new GameObject("radio");
  var g=root.AddComponent<ZSRGame>();
  var radio=root.AddComponent<ZSRRadio>();
  void Call(string method)=>typeof(ZSRRadio).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(radio,null);
  void Frame()=>Call("LateUpdate");
  Call("Awake");
  var channel=root.GetComponent<AudioSource>();
  g.Level=1;g.State=ZSRState.Briefing;
  Frame();Frame();
  Assert(radio.Speaking && channel.starts==1 && channel.clip.path=="Audio/RadioMax10","Intro once");
  g.DialogueIndex=1;Frame();
  Assert(channel.starts==2 && channel.clip.path=="Audio/RadioEva10","Eva replaces Max");
  g.State=ZSRState.Playing;Frame();
  Assert(!channel.playing && channel.clip==null,"Stop intro");
  foreach(int hero in new[]{0,1})
  {
   g.SelectedHero=hero;g.Run=new ExpeditionRun();Frame();
   for(int n=0;n<10;n++)
   {
    Assert(!string.IsNullOrEmpty(Expedition.PartnerCall(hero,n)),"Sibling subtitle");
    if(n==0)Assert(Expedition.PartnerCall(hero,n)==(hero==0?"Яма! Обходи!":"Провал! В сторону!"),"Wrong voice text");
    g.Run.events++;g.Run.radio=n;g.Run.radioTime=3;
    int before=channel.starts;Frame();Frame();
    Assert(channel.starts==before+1 && channel.clip.path=="Audio/Radio"+(hero==0?"Eva":"Max")+n,"Correct sibling");
    g.State=ZSRState.Paused;Frame();Assert(channel.paused,"Pause");
    g.State=ZSRState.Playing;Frame();Assert(!channel.paused && channel.starts==before+1,"Resume once");
   }
  }
  int starts=channel.starts;
  g.Run.events++;g.Run.radio=Expedition.RadioCount;Frame();
  Assert(channel.starts==starts,"A caption-only code must not play the prologue");
  g.State=ZSRState.Menu;Frame();Assert(!channel.playing && channel.clip==null,"Menu cancels");
  g.muteVoice=1;g.Run=new ExpeditionRun();g.State=ZSRState.Briefing;Frame();
  Assert(!channel.playing,"Voice setting");
  Console.WriteLine("RADIO PASS: 22 resource paths, intro page change, both speakers, event deduplication, pause, resume, menu and mute.");
 }
}
