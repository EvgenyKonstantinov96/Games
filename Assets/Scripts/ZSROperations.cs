using System;
using UnityEngine;
using UnityEngine.UI;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRInterface
    {
        int baseTab,slotIndex,bookPage;
        static readonly string[] Tabs={"Убежище","Режимы","Набор","Оружие","Журнал","Задачи","Мутанты","Опции"};
        static readonly string[] Quality={"Авто","Экономия","Высокое"};
        readonly Text[] stocks=new Text[3];
        readonly int[] lastStocks=new int[3];
        Text skillText,streakText,powerText,radioText;
        RectTransform radioPanel;
        int previousRadio;
        Button skillButton;
        (int charge,int seconds,int streak,int gap,int special,int meters) fieldShown;
        int previousPower;
        void Operations(ZSRGame g)
        {
            TitleBar("ШТАБ",g);
            Label(Money(g.Coins)+" мон.",202,19,165,44,15,Gold,TextAnchor.MiddleRight);
            for(int i=0;i<Tabs.Length;i++)
            {
                int n=i;
                Button(Tabs[i],12+92*(i%4),101+52*(i/4),89,47,i==baseTab?Orange:Cyan,()=>{baseTab=n;bookPage=0;},12);
            }
            HudFrame("Operations",10,214,370,527,HudRim);
            if(baseTab==1)
            {
                for(int i=0;i<8;i++)
                {
                    int n=i,y=225+i*63;
                    var row=ButtonSurface(Expedition.Routes[n],19,y,352,57,i==0?Orange:Cyan,()=>g.Launch((Route)n));
                    ButtonCaption(Expedition.Routes[n],12,1,229,26,15,Color.white,TextAnchor.MiddleLeft,row.transform);
                    string record=n==1?g.Read("record1")+" м":g.Read("record"+n)+" убийств";
                    Label(n==7 && g.Read("daily")==Expedition.Day?"Выполнено":record,235,2,106,23,11,Gold,TextAnchor.MiddleRight,parent:row.transform);
                    Label(n==7?ZSRGame.DailyGoal(Expedition.Day):Expedition.Rules[n],12,25,332,27,12,TextMuted,TextAnchor.MiddleLeft,false,row.transform);
                }
            }
            else if(baseTab==0 || baseTab==3)
            {
                bool weapon=baseTab==3;
                string heading=weapon ? WeaponNames[(int)g.Weapon]+"   •   "+Expedition.Rarity[Math.Min(5,Expedition.BitCount(g.ModMask))] : "Убежище   •   Постройки";
                Label(heading,22,222,347,34,16,Gold);
                for(int i=0;i<8;i++)
                {
                    int n=i,y=263+i*58,price=g.Price(i,weapon),rank=weapon?((g.ModMask>>i)&1):g.Read("room"+i);
                    bool max=rank==(weapon?1:3);
                    Block("facility",19,y,352,54,rank>0?PanelLight:Panel);
                    Label((weapon?Expedition.Mods:Expedition.Rooms)[i],30,y+1,206,25,14,Color.white,TextAnchor.MiddleLeft);
                    Label((weapon?Expedition.Effects:Expedition.Perks)[i],30,y+24,222,25,11,TextMuted,TextAnchor.MiddleLeft,false);
                    for(int j=0;j<(weapon?1:3);j++)Block("rank",205+j*11,y+9,8,11,j<rank?Gold:Dark);
                    string caption=max?"ГОТОВО":price==0?"УР. "+(weapon?1+12*i:1+20*rank):Money(price)+" мон.";
                    Button(caption,253,y+4,112,46,Cyan,()=>g.Buy(n,weapon),12,price>0 && price<=g.Coins);
                }
            }
            else if(baseTab==2)
            {
                Label("Выберите ячейку, затем предмет",18,221,354,29,14,Cyan);
                for(int i=0;i<3;i++)
                {
                    int n=i;
                    Button((i+1)+"  "+Expedition.Tools[g.Slot(i)],19+118*i,255,113,46,i==slotIndex?Orange:Cyan,()=>slotIndex=n,12);
                }
                for(int i=0;i<13;i++)
                {
                    int n=i,level=Expedition.Unlock[i];
                    bool unlocked=level<=g.UnlockedLevel;
                    var item=ButtonSurface(Expedition.Tools[i],19+i%2*178,312+i/2*49,174,45,
                        g.Slot(slotIndex)==i?Orange:Cyan,()=>g.Equip(slotIndex,n),unlocked);
                    if(i>=3)Image(Resources.Load<Texture2D>("UI/tool_"+i),3,2,41,41,false,item.transform);
                    ButtonCaption(Expedition.Tools[i]+(unlocked?"":" • "+level),i>=3?43:2,0,i>=3?127:170,45,12,
                        unlocked?Color.white:TextMuted,TextAnchor.MiddleCenter,item.transform);
                }
                Label(Expedition.ToolTips[g.Slot(slotIndex)],23,654,344,34,13,Gold);
                Button("НАЧАТЬ ЗАБЕГ",20,689,350,45,Orange,()=>g.Launch(Route.Campaign),14);
            }
            else if(baseTab==4 || baseTab==6)
            {
                bool book=baseTab==4;
                int count=book?11:10;
                int n=Math.Clamp(bookPage,0,count-1);
                int arc=Expedition.Arc(g.Level);
                Image(ChapterSky(g.Chapter),21,229,348,162,true,alpha:.67f);
                Label(book?"ПУТЕВЫЕ ЗАПИСКИ":"СПРАВОЧНИК УГРОЗ",28,235,334,30,13,Color.white);
                Label(book?Expedition.Chapters[n]:Expedition.Strains[n+1],27,303,336,58,22,Color.white);
                bool unlocked=book?g.Read("note"+n)>0 || g.ClearedLevel>=Expedition.ArcEnd(n):g.Read("strain"+(n+1))>0;
                Label(book?(unlocked?"Запись найдена":"Откроется после ур. "+Expedition.ArcEnd(n)):unlocked?"Встречен":"Разведданные",25,414,340,29,15,Gold);
                Label(book?(unlocked?Expedition.Journal[n]:"Текущая глава\n"+Expedition.Chapters[arc]):Expedition.Tactics[n+1],37,460,316,110,17,Color.white);
                Button("‹",23,586,90,54,Cyan,()=>bookPage=n-1,24,n>0);
                Label((n+1)+" / "+count,120,586,150,54,16,TextMuted);
                Button("›",277,586,90,54,Cyan,()=>bookPage=n+1,24,n+1<count);
                Button(book?"ТЕКУЩАЯ ГЛАВА":"БОНУСНЫЕ ВОРОТА",23,670,344,48,Cyan,()=>{if(book) bookPage=arc;else baseTab=8;},14);
            }
            else if(baseTab==5)
            {
                int day=Expedition.Day;
                int kills=g.Read("weekPeriod")==day/7?g.Read("week"):0;
                int dodge=g.Read("seasonPeriod")==day/90?g.Read("season"):0;
                string[] tasks={ZSRGame.DailyGoal(day),"Неделя   •   Убить 150 заражённых","Сезон   •   50 уклонений","Макс   •   10 побед","Ева   •   10 побед","Без единого удара","Лучшая серия","Звёзды кампании"};
                string[] value={g.Read("daily")==day?"Готово":"+600",kills+" / 150",dodge+" / 50",g.Read("hero0")+" / 10",g.Read("hero1")+" / 10",g.Read("clean")>0?"Есть":"+100",g.Read("combo").ToString(),g.Read("stars")+" / 3000"};
                for(int i=0;i<8;i++)
                {
                    int y=231+i*51;
                    Block("challenge",20,y,350,46,PanelLight);
                    Label(tasks[i],28,y,246,46,13,Color.white,TextAnchor.MiddleLeft);
                    Label(value[i],270,y,89,46,12,Gold,TextAnchor.MiddleRight);
                }
                Label("За неделю +1200, за сезон +3500 монет.\n10 побед героем открывают его полевой окрас.",24,646,342,70,13,Cyan);
            }
            else if(baseTab==8)
            {
                for(int i=0;i<10;i++)
                {
                    Label(Expedition.Gates[i],24,227+i*46,83,44,14,Gold);
                    Label(Expedition.GateTips[i],111,227+i*46,250,44,14,Color.white,TextAnchor.MiddleLeft);
                }
                Button("БАЗОВЫЕ ВОРОТА",24,690,342,46,Cyan,g.GoBonuses,14);
            }
            else
            {
                Label("Качество графики",21,239,348,38,18,Color.white);
                for(int i=0;i<3;i++)
                {
                    int n=i;
                    Button(Quality[i],19+118*i,295,113,48,g.Read("quality")==n?Orange:Cyan,()=>g.Setting("quality",n),12);
                }
                for(int i=0;i<2;i++)
                {
                    int n=i;
                    bool available=g.Read("hero"+i)>=10;
                    Button((i==0?"Макс":"Ева")+"   •   "+(!available?"Нужно 10 побед":g.Read("skin"+i)==1?"Полевой":"Стандартный"),
                        24,372+i*58,342,49,Cyan,()=>g.Setting("skin"+n,1-g.Read("skin"+n)),14,available);
                }
                Label("Макс • Ярость, 6 с без перезарядки.\nРывком можно пробить завал.\nЕва • Концентрация, 5 с замедления.\nНавык заряжают убийства и уклонения.\n\nQ — навык     1 / 2 / 3 — предметы\nW — рывок     S — шаг",24,485,342,174,14,TextMuted);
                bool muted=g.Read("muteVoice")==1;
                Button(muted?"ГОЛОСА  •  ВЫКЛ.":"ГОЛОСА  •  ВКЛ.",24,674,342,48,Cyan,
                    ()=>g.Setting("muteVoice",muted?0:1),14);
            }
        }

        void DrawFieldKit(ZSRGame g,float bottom)
        {
            for(int i=0;i<3;i++)
            {
                int n=i,tool=g.Run.slots[i];
                string name=Expedition.Tools[tool].ToUpperInvariant();
                lastStocks[i]=-1;
                if(tool<3)stocks[i]=Ability(i,(ItemType)tool,name,158+76*i,bottom,()=>g.UseSlot(n),g.IsRunning);
                else
                {
                    var b=ButtonSurface(name,158+76*i,bottom,72,80,Cyan,()=>g.UseSlot(n),g.IsRunning,false,HudGlass);
                    itemButtons[i]=b;
                    Image(Resources.Load<Texture2D>("UI/tool_"+tool),5,0,60,58,false,b.transform);
                    ButtonCaption(name,0,58,72,20,10,Color.white,TextAnchor.MiddleCenter,b.transform);
                    stocks[i]=ButtonCaption("",37,0,32,21,14,Gold,TextAnchor.MiddleRight,b.transform);
                }
            }
            float y=bottom-77;
            radioPanel=Block("Radio",26,y-52,338,47,HudGlass);
            radioText=Label("",8,0,322,47,13,Color.white,TextAnchor.MiddleCenter,false,radioPanel);
            radioPanel.gameObject.SetActive(false);
            previousRadio=-1;
            skillButton=ButtonSurface("НАВЫК",8,y,120,47,Orange,g.Skill,false,false);
            skillText=ButtonCaption("",2,1,116,44,12,Color.white,TextAnchor.MiddleCenter,skillButton.transform);
            Block("pursuit",132,y,250,47,HudGlass);
            streakText=Label("",137,y,240,23,12,Color.white);
            powerText=Label("",137,y+21,240,23,11,Gold);
            fieldShown=(-1,-1,-1,-1,-1,-1);
            previousPower=-1;
        }
        void UpdateFieldKit(ZSRGame g)
        {
            bool live=g.IsRunning && g.Hero.Health>0;
            var r=g.Run;
            for(int i=0;i<3;i++)
            {
                int tool=r.slots[i];
                int value=g.Stock(i);
                bool drone=tool==2 && g.DroneSeconds>0;
                int code=drone?-2-Mathf.CeilToInt(g.DroneSeconds):value;
                if(code!=lastStocks[i])
                {
                    lastStocks[i]=code;
                    stocks[i].text=drone?(-code-2)+"с":value.ToString();
                }
                SetEnabled(itemButtons[i],live && value>0 && !drone && (tool==2 || !g.Hero.IsUsingItem) && (tool!=0 || g.Hero.Health<g.Hero.MaxHealth));
            }
            SetEnabled(skillButton,live && r.charge==100 && r.special<=0);
            int timer=Mathf.CeilToInt(r.special),gap=Mathf.CeilToInt(r.gap);
            int info=r.route==Route.Endless?(int)r.distance:r.route==Route.Hunt?r.bosses:r.rescued;
            int ticks=Mathf.CeilToInt(r.eventTime);
            int message=r.radioTime>0 && live ? r.radio:-1;
            if(message!=previousRadio)
            {
                previousRadio=message;
                radioPanel.gameObject.SetActive(message>=0);
                if(message>=0)radioText.text=(g.SelectedHero==0?"ЕВА  •  ":"МАКС  •  ")+Expedition.Radio[message];
            }
            int extra=0;
            for(int i=0;i<10;i++)if(r.powers[i]>0)extra=extra*397+(i+1)*32+Mathf.CeilToInt(r.powers[i]);
            var state=(r.charge,timer,r.streak,gap,r.eventKind*4+ticks,info);
            if(fieldShown==state && previousPower==extra)return;
            fieldShown=state;
            previousPower=extra;
            skillText.text=(g.SelectedHero==0?"ЯРОСТЬ":"ФОКУС")+" "+(timer>0?timer+"с":r.charge+"%");
            streakText.text="ОРДА  "+gap+" м    •    СЕРИЯ  "+r.streak;
            streakText.color=gap<=8?Orange:Color.white;
            string line="";
            for(int i=0;i<10;i++)if(r.powers[i]>0)line+=Expedition.Gates[i]+" "+Mathf.CeilToInt(r.powers[i])+"с   ";
            if(ticks>0)
            {
                string side=r.eventX<0?"СЛЕВА":"СПРАВА";
                string action=r.eventKind<=2?"ОПАСНО":r.eventKind==6?"РЫВОК":r.eventKind==9?"РИСК":"СПАСЕНИЕ";
                powerText.text=action+" "+side+"   "+ticks+" с";
            }
            else powerText.text=line.Length>0?line:g.Goal;
        }
        void ModeResults(ZSRGame g,bool victory)
        {
            float y=ModalDark(412);
            Label(Expedition.Routes[(int)g.Run.route].ToUpperInvariant(),22,y+20,346,45,21,Color.white);
            Label(g.Run.route==Route.Endless?"ДИСТАНЦИЯ":victory?"ПОБЕДА":"ПОРАЖЕНИЕ",25,y+75,340,38,19,victory?Green:Gold);
            Label(g.RunResult,25,y+120,340,50,16,Color.white);
            Label("Монеты  +"+Money(g.Payout)+"    •    Серия  "+g.Run.best,25,y+180,340,40,15,Gold);
            Button("ПОВТОРИТЬ",34,y+241,322,62,Orange,g.Retry);
            Button("В МЕНЮ",34,y+320,322,56,Cyan,g.GoMenu);
        }
    }
}
