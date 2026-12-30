using System;
using UnityEngine;
using UnityEngine.UI;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRInterface
    {
        const int ConversationTab = 10;
        int baseTab,slotIndex;
        bool talkingToMedic;
        int memoryIndex;
        static readonly string[] Quality={"Авто","Экономия","Высокое"};
        readonly Text[] stocks=new Text[3];
        readonly int[] lastStocks=new int[3];
        Text skillText,streakText,powerText,radioText;
        RectTransform radioPanel;
        int previousRadio;
        bool radioHasBossRow;
        Button skillButton;
        Meter skillCharge, linkWindow;
        (int charge,int seconds) skillShown;
        (int streak,int gap,int clock) pursuitShown;
        (int kind,int side,int ticks,int first,int second,int count,int objective,LinkEffect effect,int seconds,int offer) objectiveShown;
        readonly Texture2D[] toolArts=new Texture2D[Expedition.Tools.Length];
        Texture2D ToolArt(int id)
        {
            if(id<3)return itemArts[id];
            if(toolArts[id]==null)toolArts[id]=Resources.Load<Texture2D>("UI/tool_"+id);
            return toolArts[id];
        }
        bool workshopFromArsenal;
        int selectedMod;

        void BaseHeader(ZSRGame g, string title, string subtitle, Action back)
        {
            Block("section header",0,0,W,82,HudGlass);
            Button("←",13,13,48,49,Cyan,back,25);
            HudCaption(title,74,6,181,40,22,TextAnchor.MiddleLeft,content);
            Wallet(g.Coins,260,16);
#if UNITY_EDITOR
            if(g.IsTesting) subtitle=TestNotice;
#endif
            Label(subtitle,75,44,181,22,12,Cyan,TextAnchor.MiddleLeft);
            Block("section divider",14,79,362,1,HudRim);
        }

        void OpenWorkshop(bool arsenal)
        {
            workshopFromArsenal=arsenal;
            baseTab=3;
        }

        void CrewPortrait(Texture2D atlas,bool medic,bool present,float x,float y,float size)
        {
            if(atlas==null)return;
            var face=Rect("Portrait",content,x,y,size,size).gameObject.AddComponent<RawImage>();
            face.texture=atlas;
            face.uvRect=new UnityEngine.Rect(medic?0f:.5f,0f,.5f,1f);
            face.color=present?Color.white:new Color(.46f,.54f,.66f,.78f);
            face.raycastTarget=false;
        }

        void Shelter(ZSRGame g)
        {
            BaseHeader(g,"УБЕЖИЩЕ","ЭТАЖ 17",g.GoMenu);
            bool medic=ZSRApartmentPlan.Present(2,g.ClearedLevel);
            bool mechanic=ZSRApartmentPlan.Present(3,g.ClearedLevel);
            HudFrame("Lookout",11,89,ZSRApartmentPlan.ViewWidth+2,ZSRApartmentPlan.ViewHeight+2,HudRim);
            var view=Rect("Apartment",content,12,90,ZSRApartmentPlan.ViewWidth,ZSRApartmentPlan.ViewHeight);
            var display=view.gameObject.AddComponent<RawImage>();
            display.color=Color.white;
            display.raycastTarget=false;
            view.gameObject.AddComponent<ZSRApartment>().Open(g.SelectedHero,g.ClearedLevel,g.Read("quality")==1);

            // Match the hit areas to the walls, leaving the central walkway
            // and all four silhouettes clear. Equipment remains available below.
            void Room(string title,int room,Action visit)
            {
                bool open=ZSRApartmentPlan.Present(room,g.ClearedLevel);
                int x=room%2==0?16:197;
                int y=room>=2?94:278;
                var hit=ButtonSurface(title,x,y,177,room>=2?184:185,Cyan,visit,open);
                hit.targetGraphic.color=Color.clear;
                int w=open?(room>=2?104:137):141;
                int l=(177-w)/2, top=open?(room>=2?3:156):72;
                Block("room plaque",l,top,w,open?23:47,HudGlass,hit.transform);
                ButtonCaption(title,l,top,w,23,11,open?Color.white:TextMuted,TextAnchor.MiddleCenter,hit.transform);
                if(!open)
                {
                    int at=room==2?Expedition.MedicAt:Expedition.MechanicAt;
                    ButtonCaption("ПОСЛЕ УР. "+at,l,top+21,w,21,12,Gold,TextAnchor.MiddleCenter,hit.transform);
                }
            }
            Room("МЕДПУНКТ",2,g.GoItems);
            Room("МАСТЕРСКАЯ",3,()=>OpenWorkshop(false));
            Room(g.SelectedHero==1?"КОМНАТА ЕВЫ":"КОМНАТА МАКСА",0,g.GoHeroes);
            Room("РАЦИЯ  •  ЖУРНАЛ",1,() => OpenJournal(g, JournalSection.Chronicle));
            var portraits=Resources.Load<Texture2D>("UI/crew");
            void Resident(int y, bool here, bool doctor, int at, string name, string skill)
            {
                HudFrame("Survivor",12,y,366,62,here?HudRim:PanelLight);
                CrewPortrait(portraits,doctor,here,19,y+5,52);
                Label(name,80,y+4,200,25,15,here?Color.white:TextMuted,TextAnchor.MiddleLeft);
                Label(here?skill:"После победы на ур. "+at,80,y+28,285,30,14,here?Gold:TextMuted,TextAnchor.MiddleLeft,false);
                if (!here) return;
                int count = ZSRChronicle.MemoryCount(doctor,g.ClearedLevel);
                if (count == 0) return;
                string action = doctor ? "БЕСЕДЫ С ЛИДОЙ" : "БЕСЕДЫ С СЕМЁНОМ";
                var talk = ButtonSurface(action,12,y,366,62,Cyan,() =>
                {
                    talkingToMedic=doctor;
                    memoryIndex=count-1;
                    baseTab=ConversationTab;
                });
                talk.targetGraphic.color=Color.clear;
                ButtonCaption("БЕСЕДЫ  "+count+"  ›",234,4,119,23,12,Cyan,TextAnchor.MiddleRight,talk.transform);
            }
            Resident(477,medic,true,Expedition.MedicAt,"ЛИДА   /   МЕДИК","Аптечка лечит на 10 HP больше");
            Resident(545,mechanic,false,Expedition.MechanicAt,"СЕМЁН   /   МЕХАНИК","Скидка 10% на модули оружия");
            Button("В ЗАБЕГ",13,614,364,60,Orange,()=>g.Launch(Route.Campaign),23);
            Button("Набор",13,685,115,52,Cyan,()=>baseTab=2,15);
            Button("Оружие",137,685,116,52,Cyan,()=>OpenWorkshop(false),15);
            Button("Комнаты",262,685,115,52,Cyan,()=>baseTab=9,15);
        }

        // Nine transparent cells per weapon. Preview the actual combination
        // without an extra camera or a RenderTexture in the mobile menu.
        static readonly string[] BenchArt={"UI/bench_pistol","UI/bench_rifle","UI/bench_shotgun","UI/bench_minigun"};
        void FittedWeapon(WeaponType weapon,int mask,int inspect,float top)
        {
            var atlas=Resources.Load<Texture2D>(BenchArt[(int)weapon]);
            if(atlas==null)
            {
                Image(arsenalPortraits[(int)weapon],22,top,346,140,false);
                return;
            }
            const float width=346f;
            var mounts=new ZSRWorkshop(weapon,Vector3.one);
            int visible=inspect<0 ? mask : mask|(1<<inspect);
            for(int cell=0;cell<=8;cell++)
            {
                int id=cell-1;
                if(id>=0 && (visible&(1<<id))==0)continue;
                float shift=id<0?0f:mounts.PreviewOffset(id,visible)*width/mounts.DisplayWidth;
                var pane=Rect("Workbench layer",content,22+shift,top,width,width*.4f).gameObject.AddComponent<RawImage>();
                pane.texture=atlas;
                pane.uvRect=new UnityEngine.Rect((cell%3)/3f,(2-cell/3)/3f,1f/3f,1f/3f);
                pane.raycastTarget=false;
                pane.color=Color.white;
            }
        }

        string ModuleBenefit(ZSRGame g,int id,bool fitted)
        {
            var data=ZSRWeaponProfile.For(g.Weapon);
            if(id==1)
            {
                int capacity=Expedition.Magazine(data.Magazine,2);
                return fitted?"В магазине "+capacity+" патр.":"Магазин   "+data.Magazine+"  →  "+capacity+" патр.";
            }
            if(id==3)return "Отдача слабее на "+Mathf.RoundToInt((1-ZSRWorkshop.Brake)*100)+"%";
            if(id==4)
            {
                int rank=g.WeaponLevelFor(g.Weapon);
                int damage=data.Damage(rank);
                int value=Mathf.RoundToInt(damage*Expedition.DamageScale(g.Read("room0"),0));
                int boosted=Mathf.RoundToInt(damage*Expedition.DamageScale(g.Read("room0"),16));
                return fitted?"Урон   "+boosted+"  (+8%)":"Урон   "+value+"  →  "+boosted+"  (+8%)";
            }
            return Expedition.Effects[id];
        }

        void Workshop(ZSRGame g)
        {
            BaseHeader(g,"МАСТЕРСКАЯ",WeaponNames[(int)g.Weapon],()=>{
                if(workshopFromArsenal) g.GoArsenal();
                else baseTab=0;
            });
            int mask=g.ModMask;
            HudFrame("Workbench",12,91,366,184,HudRim);
            Image(ChapterSky(g.Chapter),14,93,362,180,true,alpha:.67f);
            FittedWeapon(g.Weapon,mask,selectedMod,97);
            bool preview=(mask&(1<<selectedMod))==0;
            Block("workbench rail",14,238,362,35,HudGlass);
            Label(preview?"ПРИМЕРКА":Expedition.Rarity[Math.Min(5,Expedition.BitCount(mask))],24,238,211,35,14,Gold,TextAnchor.MiddleLeft);
            Label("Установлено  "+Expedition.BitCount(mask)+" / 8",225,238,139,35,12,Color.white,TextAnchor.MiddleRight);
            for(int i=0;i<8;i++)
            {
                int n=i;
                bool selected=i==selectedMod, mounted=(mask&(1<<i))!=0;
                var cell=ButtonSurface(Expedition.Mods[i],12+(i%4)*93,286+105*(i/4),87,99,Cyan,
                    ()=>selectedMod=n,skinTint:selected?Orange:mounted?Cyan:HudRim);
                Block("tray inset panel",selected?3:2,selected?3:2,selected?81:83,selected?93:95,selected?PanelLight:HudGlass,cell.transform);
                Image(Resources.Load<Texture2D>("UI/mod_"+i),6,4,75,67,false,cell.transform);
                ButtonCaption(Expedition.Mods[i],1,67,85,27,11,selected?Gold:Color.white,TextAnchor.MiddleCenter,cell.transform);
                if(mounted) Block("fitted",19,91,49,3,Cyan,cell.transform);
            }
            int id=selectedMod, cost=g.Price(id,true);
            bool fitted=(mask&(1<<id))!=0;
            HudFrame("Specification",12,501,366,154,HudRim);
            HudCaption(Expedition.Mods[id].ToUpperInvariant(),26,511,260,34,20,TextAnchor.MiddleLeft,content);
            Label(ModuleBenefit(g,id,fitted),26,549,337,40,16,Color.white,TextAnchor.MiddleLeft,false);
            string hint=fitted?"Уже на оружии":cost==0?"Станет доступно на ур. "+Expedition.ModuleLevel(id,g.WeaponUnlockLevel(g.Weapon)):
                g.Coins<cost?"Не хватает "+Money(cost-g.Coins)+" мон.":
                g.ClearedLevel>=Expedition.MechanicAt?"Семён уже вычел 10% из цены":"Установка только на выбранное оружие";
            Label(hint,26,596,337,40,14,TextMuted,TextAnchor.MiddleLeft,false);
            Button(fitted?"УСТАНОВЛЕНО":cost==0?"ЗАКРЫТО":"УСТАНОВИТЬ   •   "+Money(cost)+" мон.",
                13,670,364,66,Orange,()=>g.Buy(id,true),19,cost>0 && cost<=g.Coins);
        }

        void Memories(ZSRGame g, int count)
        {
            bool doctor=talkingToMedic;
            int index=Math.Clamp(memoryIndex,0,count-1);
            var pair=ZSRChronicle.Conversation(doctor,index,g.ClearedLevel,g.Read("choice"));
            BaseHeader(g,"УБЕЖИЩЕ","РАЗГОВОРЫ",()=>baseTab=0);
            HudFrame("Exchange",12,94,366,465,HudRim);
            Label("ПОСЛЕ УРОВНЯ  "+pair.Level,22,107,346,26,12,Gold);
            HudCaption(pair.Title.ToUpperInvariant(),22,133,346,42,21,TextAnchor.MiddleCenter,content);
            Block("divider",32,182,326,1,HudRim);
            CrewPortrait(Resources.Load<Texture2D>("UI/crew"),doctor,true,28,201,65);
            ButtonCaption(doctor?"ЛИДА":"СЕМЁН",106,197,245,30,17,Cyan,TextAnchor.MiddleLeft,content);
            Label(pair.Voice,106,231,247,127,16,Color.white,TextAnchor.UpperLeft,false);
            Block("divider",32,364,326,1,HudRim);
            Image(Resources.Load<Texture2D>("UI/dialogue_face_"+(doctor?"eva":"max")),28,385,65,65,false);
            ButtonCaption(doctor?"ЕВА":"МАКС",106,381,245,30,17,Gold,TextAnchor.MiddleLeft,content);
            Label(pair.Reply,106,416,247,133,16,Color.white,TextAnchor.UpperLeft,false);
            Button("‹",16,577,91,53,Cyan,()=>memoryIndex=index-1,24,index>0);
            Label((index+1)+" / "+count,111,577,168,53,16,TextMuted);
            Button("›",283,577,91,53,Cyan,()=>memoryIndex=index+1,24,index+1<count);
            Button("В КВАРТИРУ",16,647,358,59,Orange,()=>baseTab=0,18);
        }

        void Operations(ZSRGame g)
        {
            if (baseTab == ConversationTab)
            {
                int count = ZSRChronicle.MemoryCount(talkingToMedic,g.ClearedLevel);
                if (count>0) { Memories(g,count); return; }
                baseTab=0;
            }
            if(baseTab==0){Shelter(g);return;}
            if(baseTab==3){Workshop(g);return;}
            BaseHeader(g,"УБЕЖИЩЕ","ЭТАЖ 17",()=>baseTab=0);
            Button("Комнаты",13,97,116,49,baseTab==9?Orange:Cyan,()=>baseTab=9,14);
            Button("Набор",137,97,116,49,baseTab==2?Orange:Cyan,()=>baseTab=2,14);
            Button("Опции",261,97,116,49,baseTab==7?Orange:Cyan,()=>baseTab=7,14);
            Button("Журнал",13,154,178,48,Cyan,()=>OpenJournal(g, JournalSection.Bestiary),14);
            Button("Оружие",199,154,178,48,Cyan,()=>OpenWorkshop(false),14);
            HudFrame("Operations",10,214,370,527,HudRim);
            if(baseTab==9)
            {
                Label("Улучшения комнат",22,222,347,34,16,Gold);
                for(int i=0;i<8;i++)
                {
                    int n=i,y=263+i*58,price=g.Price(i,false),rank=g.Read("room"+i);
                    Block("facility card",19,y,352,54,rank>0?PanelLight:Panel);
                    Label(Expedition.Rooms[i],30,y+1,206,25,14,Color.white,TextAnchor.MiddleLeft);
                    Label(Expedition.Perks[i],30,y+24,222,25,11,TextMuted,TextAnchor.MiddleLeft,false);
                    for(int j=0;j<3;j++)Block("rank",205+j*11,y+9,8,11,j<rank?Gold:Dark);
                    string caption=rank>=3?"ГОТОВО":price==0?"УР. "+Expedition.RoomLevel(i,rank+1):Money(price)+" мон.";
                    Button(caption,253,y+4,112,46,Cyan,()=>g.Buy(n,false),12,price>0 && price<=g.Coins);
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
                int chosen=g.Slot(slotIndex);
                for(int i=0;i<Expedition.Tools.Length;i++)
                {
                    int n=i,level=Expedition.Unlock[i];
                    bool unlocked=level<=g.UnlockedLevel;
                    var item=ButtonSurface(Expedition.Tools[i],19+i%2*178,312+i/2*49,174,45,
                        chosen==i?Orange:Cyan,()=>g.Equip(slotIndex,n),unlocked);
                    Image(ToolArt(i),3,2,41,41,false,item.transform);
                    ButtonCaption(Expedition.Tools[i]+(unlocked?"":" • "+level),43,0,127,45,12,
                        unlocked?Color.white:TextMuted,TextAnchor.MiddleCenter,item.transform);
                }
                Label(Expedition.ToolTips[chosen],23,654,344,34,13,Gold);
                Button("НАЧАТЬ ЗАБЕГ",20,689,350,45,Orange,()=>g.Launch(Route.Campaign),14);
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
                Label("Макс • Ярость, 6 с без перезарядки.\nРывком можно пробить завал.\nЕва • Концентрация, 5 с замедления.\nНавык заряжают убийства и уклонения.\n\nQ — навык   •   1 / 2 / 3 — предметы\nW — рывок   •   S — замедление",24,479,342,132,14,TextMuted);
                Button(ZSRLocale.Text("Язык")+"  •  "+ZSRLocale.Name,24,615,342,48,Cyan,()=>choosingLanguage=true,14);
                bool muted=g.Read("muteVoice")==1;
                Button(muted?"ГОЛОСА  •  ВЫКЛ.":"ГОЛОСА  •  ВКЛ.",24,674,342,48,Cyan,
                    ()=>g.Setting("muteVoice",muted?0:1),14);
            }
        }

        const float FieldControlsHeight = 165f;
        void DrawFieldKit(ZSRGame g,float bottom)
        {
            for(int i=0;i<3;i++)
            {
                int n=i,tool=g.Run.slots[i];
                string name=Expedition.Tools[tool].ToUpperInvariant();
                lastStocks[i]=-1;
                stocks[i]=Ability(i,tool,name,158+76*i,bottom,()=>g.UseSlot(n),g.IsRunning);
            }
            float y=H-FieldControlsHeight;
            // Keep the feet, ground warnings and the optional boss row clear.
            // The partner speaks. Keep the portrait separate from the
            // subtitle so the longest line fits without shrinking the type.
            bool eva = g.SelectedHero == 0;
            radioHasBossRow = g.BossAlive;
            radioPanel = HudFrame("Radio", 24, RadioTop(radioHasBossRow), 342, 38, HudRim);
            Image(Resources.Load<Texture2D>("UI/dialogue_face_" + (eva ? "eva" : "max")),
                4, 3, 32, 32, true, radioPanel);
            var channel = eva ? Gold : Cyan;
            Label(eva ? "ЕВА" : "МАКС", 43, 2, 46, 14, 11, channel, TextAnchor.MiddleLeft, true, radioPanel);
            float start = eva ? 73 : 84;
            for (int i = 0; i < 5; i++)
            {
                float height = i == 2 ? 10 : i % 2 == 0 ? 4 : 7;
                Block("Radio signal", start + i * 4, 9 - height * .5f, 2, height, channel, radioPanel);
            }
            Block("Radio rule", start + 24, 9, 306 - start, 1, HudRim, radioPanel);
            radioText=Label("",43,15,293,20,13,Color.white,TextAnchor.MiddleLeft,false,radioPanel);
            radioPanel.gameObject.SetActive(false);
            previousRadio=-1;
            // Disabled artwork is permanent on a static button. Here readiness
            // changes during play, so let the Selectable tint the active skin.
            skillButton=ButtonSurface("НАВЫК",8,y,120,47,Orange,g.Skill,true,false);
            skillText=ButtonCaption("",2,0,116,38,12,Color.white,TextAnchor.MiddleCenter,skillButton.transform);
            Block("charge track",12,35,96,4,Dark,skillButton.transform);
            skillCharge=Bar("charge",12,35,96,4,Cyan,skillButton.transform);
            Block("pursuit panel",132,y,250,47,HudGlass);
            streakText=Label("",137,y,240,23,12,Color.white);
            powerText=Label("",137,y+21,240,23,11,Gold);
            linkWindow=Bar("gate link time",142,y+44,230,2,Gold);
            linkWindow.Set(0);
            skillShown=(-1,-1);
            pursuitShown=(-1,-1,-1);
            objectiveShown=(-2,0,0,0,0,0,0,LinkEffect.None,0,0);
        }
        // Below the notice and optional strike countdown, never over them.
        float RadioTop(bool boss) => bonusTop + (boss ? 92f : 52f);

        void UpdateFieldKit(ZSRGame g, bool boss, bool acidThreat)
        {
            bool live=g.IsRunning && g.Hero.Health>0;
            var r=g.Run;
            for(int i=0;i<3;i++)
            {
                int tool=r.slots[i];
                int value=g.Stock(i);
                float seconds = r.ToolRemaining(tool, g.DroneSeconds, g.BonusRemaining(BonusKind.Shield));
                bool active = seconds > 0f;
                int code = active ? -2 - Mathf.CeilToInt(seconds) : value;
                if(code!=lastStocks[i])
                {
                    lastStocks[i]=code;
                    stocks[i].text=ZSRLocale.Text(active?(-code-2)+"с":value.ToString());
                }
                SetEnabled(itemButtons[i],live && value>0 && !active && (tool==2 || !g.Hero.IsUsingItem) && (tool!=0 || g.Hero.Health<g.Hero.MaxHealth));
            }
            SetEnabled(skillButton,live && r.charge==100 && r.special<=0);
            int timer=Mathf.CeilToInt(r.special),gap=Mathf.CeilToInt(r.gap);
            if(skillShown!=(r.charge,timer))
            {
                skillShown=(r.charge,timer);
                skillText.text=ZSRLocale.Text((g.SelectedHero==0?"ЯРОСТЬ":"ФОКУС")+" "+(timer>0?timer+"с":r.charge+"%"));
                skillCharge.Set(r.charge*.01f);
            }
            bool timed=r.route is Route.Daily or Route.Rescue or Route.Hunt or Route.LastMag or Route.Survival or Route.Night;
            int clock=timed?Mathf.CeilToInt(Mathf.Max(0,g.LevelLength-g.Elapsed)):-1;
            if(pursuitShown!=(r.streak,gap,clock))
            {
                pursuitShown=(r.streak,gap,clock);
                streakText.text=ZSRLocale.Text("ОРДА  "+gap+" м    •    СЕРИЯ  "+r.streak+(timed?"    •    "+clock+" с":""));
                streakText.color=gap<=8?Orange:Color.white;
            }
            int message=r.radioTime>0 && live && (uint)r.radio < Expedition.Radio.Length ? r.radio:-1;
            // This caption uses no event index or voice slot. Keep it off
            // warning frames, and never advance it on a separate UI clock.
            string signal = live && r.Campaign && g.Elapsed >= 2.7f && g.Elapsed < 6.7f &&
                message < 0 && r.eventKind < 0 && !boss && !acidThreat &&
                g.CurrentNoticePriority == ZSRNoticePriority.Status && g.CurrentNotice.Length == 0
                ? ZSRStory.Partner(g.Level, r.finalRoute) : null;
            if (signal != null) message = Expedition.Radio.Length;
            if (message >= 0 && radioHasBossRow != boss)
            {
                radioHasBossRow = boss;
                radioPanel.anchoredPosition = new Vector2(24, -RadioTop(radioHasBossRow));
            }
            if(message!=previousRadio)
            {
                previousRadio=message;
                radioPanel.gameObject.SetActive(message>=0);
                if(message>=0)radioText.text=ZSRLocale.Text(signal ?? Expedition.Radio[message]);
            }
            // Only refresh what fits. A live lane warning always wins over buffs.
            bool distance=r.eventKind is >=0 and <=2 && r.eventDepth>0 && r.eventTime>0;
            int ticks=Mathf.CeilToInt(distance?r.eventDepth:r.eventTime), first=0,second=0,count=0;
            if(ticks==0)
            {
                for(int i=0;i<r.powers.Length;i++)
                {
                    if(r.powers[i]<=0)continue;
                    count++;
                    int key=Mathf.CeilToInt(r.powers[i])*16+i;
                    if(first==0 || key<first){second=first;first=key;}
                    else if(second==0 || key<second)second=key;
                }
            }
            int info=ticks>0 || count>0 ? 0 : r.route switch
            {
                Route.Endless=>(int)r.distance, Route.Hunt=>r.bosses, Route.Rescue=>r.rescued,
                Route.Survival=>r.phase,
                Route.LastMag=>g.Ammo == 0 ? 1 : 0,
                Route.Daily=>r.DailyKind switch {0=>g.Eliminated,2=>r.best,_=>0}, _=>0
            };
            // The slim meter survives when a route warning takes text priority.
            linkWindow.Set(Mathf.Clamp01(r.linkLeft > 0f ? r.linkLeft/ExpeditionRun.LinkDuration :
                r.linkTime/ExpeditionRun.LinkSeconds));
            int link=Mathf.CeilToInt(r.linkTime);
            if(ticks==0 && count==0 && link>0) info=-link;
            int offer = 0;
            if (ticks==0 && r.hasOffer && link>0)
            {
                // Both sides, last gate and the HP trade can change the hint.
                offer = 1 + (int)r.leftOffer + 16*(int)r.rightOffer + 256*(r.lastGate+1)
                    + (g.Hero.Health<=15 && !r.Active(Power.Triple) ? 8192 : 0);
                info = -link;
            }
            int linkSeconds = ticks > 0 ? 0 : Mathf.CeilToInt(r.linkLeft);
            var shown=(r.eventKind,r.eventX<0?-1:1,distance?-ticks:ticks,first,second,count,info,
                linkSeconds>0?r.linkEffect:LinkEffect.None,linkSeconds,offer);
            if(objectiveShown==shown)return;
            objectiveShown=shown;
            if(ticks>0)
            {
                string side=r.eventX<0?"СЛЕВА":"СПРАВА";
                string action=r.eventKind<=2?"ОПАСНО":r.eventKind==6?"РЫВОК":r.eventKind==9?"РИСК":"СПАСЕНИЕ";
                if(distance)action=r.eventKind switch {0=>"ОБВАЛ",1=>"КРУШЕНИЕ",_=>"ВЗРЫВ"};
                powerText.text=ZSRLocale.Text(action+" "+side+"   "+ticks+(distance?" м":" с"));
            }
            else if(offer!=0)
                powerText.text=ZSRLocale.Text("← "+r.LinkOffer(r.leftOffer,g.Hero.Health)+"    "+link+" с    "+
                    r.LinkOffer(r.rightOffer,g.Hero.Health)+" →");
            else if(linkSeconds>0 || first!=0)
            {
                static string Timer(int key)=>Expedition.Gates[key%16]+" "+(key/16)+"с";
                powerText.text=ZSRLocale.Text(linkSeconds>0
                    ? r.LinkCaption+"   "+linkSeconds+" с"+(first==0?"":"    "+Timer(first))+(count>1?"   +"+(count-1):"")
                    : Timer(first)+(second==0?"":"    "+Timer(second))+(count>2?"   +"+(count-2):""));
            }
            else if(link>0)
                powerText.text=ZSRLocale.Text("ДРУГОЙ БОНУС  +"+ExpeditionRun.LinkCoins+" МОНЕТ   "+link+" с");
            else if(r.route==Route.Daily)
                powerText.text = ZSRLocale.Text(r.DailyKind switch
                {
                    0 => "УНИЧТОЖЕНО  " + info + " / " + r.DailyTarget,
                    1 => "ВЫЖИТЬ В ТЕМНОТЕ",
                    _ => "ЛУЧШАЯ СЕРИЯ  " + info + " / " + r.DailyTarget
                });
            else powerText.text=ZSRLocale.Text(g.Goal);
        }
        void ModeResults(ZSRGame g,bool victory)
        {
            var run = g.Run;
            bool tour = run.Stages > 0;
            bool expired = run.route == Route.Daily && run.day != Expedition.Day;
            string title = !tour ? "ДИСТАНЦИЯ" : !victory ? "ПОРАЖЕНИЕ" :
                run.FinalStage ? "СЕРИЯ ПРОЙДЕНА" : "ЭТАП ПРОЙДЕН";
            float y = ModalDark(444);
            HudCaption(Expedition.Routes[(int)run.route].ToUpperInvariant(), 22, y+15, 346, 40, 20, TextAnchor.MiddleCenter, content);
            string step = tour ? "  " + (run.stage + 1) + "/" + run.Stages : "";
            Label(title + step, 25, y+61, 340, 36, 18, victory ? Green : Gold);
            Label(g.RunResult, 25, y+104, 340, 48, 16, Color.white);
            Label("Монеты  +" + Money(g.Payout) + "    •    Серия  " + run.best, 25, y+157, 340, 35, 15, Gold);
            string line = !tour ? "Рубежей пройдено   " + run.milestones :
                expired ? "Начался новый день. Доступна новая серия." :
                !victory ? "Прогресс серии сохранён" :
                run.stageReward > 0 ? (run.earnedMedal ? "★  " : "") + (run.horde ? "Частые волны   •   " : "") +
                    "Бонусы  +" + Money(run.stageReward) : "Пройдено с медалью   " + Expedition.BitCount(run.medalMask) + " / " + run.Stages;
            Label(line, 22, y+197, 346, 48, 14, TextMuted);
            void Routes(bool preview)
            {
                var route = run.route;
                g.GoMenu();
                g.OpenModes();
                selectedMode = preview ? route : Route.Campaign;
                chooseHorde = false;
            }
            if (tour && (victory || expired))
                Button(expired || run.FinalStage ? "НОВАЯ СЕРИЯ" : "СЛЕДУЮЩИЙ ЭТАП", 30, y+265, 330, 62, Orange, () => Routes(true));
            else Button("ПОВТОРИТЬ",30,y+265,330,62,Orange,g.Retry);
            Button("РЕЖИМЫ",30,y+346,158,56,Cyan,()=>Routes(false),15);
            Button("В МЕНЮ",202,y+346,158,56,Cyan,g.GoMenu,15);
        }
    }
}
