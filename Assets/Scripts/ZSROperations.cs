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
        Meter skillCharge, linkWindow, pursuitPressure;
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
            selectedMod=0;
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

        RectTransform apartmentView;
        int apartmentHero,apartmentCleared,apartmentQuality,selectedRoom;
        void Apartment(ZSRGame g)
        {
            Block("brass frame",4,91,ZSRApartmentPlan.ViewWidth+2,ZSRApartmentPlan.ViewHeight+2,Brass);
            if(apartmentView!=null)
            {
                apartmentView.SetParent(content,false);
                return;
            }
            apartmentCleared=g.ClearedLevel;
            apartmentHero=g.SelectedHero;
            apartmentQuality=g.Read("quality");
            apartmentView=Rect("Apartment",content,5,92,ZSRApartmentPlan.ViewWidth,ZSRApartmentPlan.ViewHeight);
            var display=apartmentView.gameObject.AddComponent<RawImage>();
            display.color=Color.white;
            display.raycastTarget=false;
            apartmentView.gameObject.AddComponent<ZSRApartment>().Open(apartmentHero,apartmentCleared,apartmentQuality==1);
        }

        bool ShowsApartment(ZSRGame g) => g.State==ZSRState.Base && (baseTab==0 || baseTab==9)
            && !choosingLanguage && !handbook;
        static readonly Color LoftDark=new Color(.052f,.05f,.06f);
        static readonly Color Brass=new Color(.65f,.49f,.31f);
        static readonly Color Parchment=new Color(.97f,.9f,.78f);
        static readonly Color LoftGlass=new Color(.087f,.076f,.075f,.90f);

        void LoftHeader(ZSRGame g,bool plan)
        {
            var back=ButtonSurface("←",7,6,47,44,Cyan,()=>{if(plan)baseTab=0;else g.GoMenu();},skinTint:Brass);
            if(plan)ButtonCaption("←",0,0,47,44,24,Parchment,TextAnchor.MiddleCenter,back.transform);
            else Icon(Symbol.Home,10,8,27,Parchment,back.transform);
            ButtonCaption("УБЕЖИЩЕ",65,4,185,26,19,Parchment,TextAnchor.MiddleLeft,content);
            string subtitle=plan?"Улучшения комнат":"ЭТАЖ 17";
#if UNITY_EDITOR
            if(g.IsTesting)subtitle=TestNotice;
#endif
            Label(subtitle,65,28,193,23,12,Gold,TextAnchor.MiddleLeft);
            Wallet(g.Coins,264,7);

            // Show the loadout of the next run, including magazine and supply upgrades.
            Block("field kit",5,55,380,34,LoftGlass);
            Image(arsenalPortraits[(int)g.Weapon],9,57,62,30,false);
            ButtonCaption(WeaponNames[(int)g.Weapon],74,56,78,32,12,Parchment,TextAnchor.MiddleLeft,content);
            int ammo=Expedition.Magazine(ZSRWeaponProfile.For(g.Weapon).Magazine,g.ModMask);
            Label(ammo.ToString(),151,55,36,34,15,Gold);
            for(int i=0;i<3;i++)
            {
                int x=190+65*i,tool=g.Slot(i);
                int count=tool<3?ZSRGame.ItemStartCount((ItemType)tool,g.ItemLevel((ItemType)tool)):
                    1+Math.Clamp(g.Read("room2"),0,3);
                if(tool==(int)ItemType.Medkit)count+=Math.Clamp(g.Read("room4"),0,3);
                Block("divider",x,61,1,22,Brass);
                Image(ToolArt(tool),x+6,58,30,28,false);
                Label(count.ToString(),x+36,55,25,34,15,Parchment);
            }
            Apartment(g);
        }

        void LoftNavigation(ZSRGame g)
        {
            Block("loft navigation",5,751,380,80,LoftGlass);
            Block("brass trim",5,751,380,1,Brass);
            void Link(int slot,string title,Symbol? icon,Action visit)
            {
                var tab=ButtonSurface(title,5+slot*76,752,76,78,Cyan,visit);
                tab.targetGraphic.color=Color.clear;
                if(slot>0)Block("divider",0,14,1,47,Brass,tab.transform);
                if(icon.HasValue)Icon(icon.Value,24,10,28,slot==2?Gold:Parchment,tab.transform);
                else for(int j=0;j<3;j++)
                {
                    Block("slider",28,16+j*8,20,2,Parchment,tab.transform);
                    Block("dial",j==1?40:31,14+j*8,5,6,Parchment,tab.transform);
                }
                ButtonCaption(title,1,39,74,32,slot==2 && baseTab==9?10:12,slot==2?Gold:Parchment,TextAnchor.MiddleCenter,tab.transform);
            }
            Link(0,"Набор",Symbol.Pack,()=>baseTab=2);
            Link(1,"Оружие",Symbol.Arsenal,()=>OpenWorkshop(false));
            if(baseTab==9)Link(2,"В КВАРТИРУ",Symbol.Home,()=>baseTab=0);
            else Link(2,"Комнаты",Symbol.Gate,()=>baseTab=9);
            Link(3,"Журнал",Symbol.Map,()=>OpenJournal(g,JournalSection.Bestiary));
            Link(4,"Опции",null,()=>baseTab=7);
        }

        // Coordinates in the fixed portrait canvas. Keep labels off faces and the table.
        static readonly (int x,int y,Symbol icon)[] Stations={
            (150,208,Symbol.Arsenal),(17,94,Symbol.Medkit),(163,94,Symbol.Pack),(251,310,Symbol.Music),
            (251,403,Symbol.Pack),(12,302,Symbol.Heroes),(131,492,Symbol.Map),(15,191,Symbol.Gate)};

        void RoomPlan(ZSRGame g)
        {
            LoftHeader(g,true);
            for(int i=0;i<Stations.Length;i++)
            {
                int n=i;
                var station=Stations[n];
                bool chosen=n==selectedRoom;
                int level=Math.Clamp(g.Read("room"+n),0,3);
                var pin=ButtonSurface(Expedition.Rooms[n],station.x,station.y,127,45,Cyan,()=>selectedRoom=n);
                pin.targetGraphic.color=Color.clear;
                var accent=chosen?Gold:Parchment;
                Block("station tag",0,5,127,35,chosen?new Color(.25f,.14f,.065f):LoftGlass,pin.transform);
                Block("station edge",0,5,2,35,chosen?Gold:Brass,pin.transform);
                Icon(station.icon,6,12,20,accent,pin.transform);
                ButtonCaption(Expedition.Rooms[n],30,6,94,23,12,accent,TextAnchor.MiddleLeft,pin.transform);
                for(int p=0;p<3;p++)Block("station progress",30+p*30,32,26,3,p<level?Gold:Brass,pin.transform);
            }
            int id=selectedRoom,rank=Math.Clamp(g.Read("room"+id),0,3),price=g.Price(id,false);
            Block("station detail",6,556,378,185,LoftGlass);
            HudCaption(Expedition.Rooms[id].ToUpperInvariant(),22,563,239,35,19,TextAnchor.MiddleLeft,content);
            Label("РАНГ "+rank+" / 3",264,565,104,30,14,Gold,TextAnchor.MiddleRight);
            Block("divider",22,605,346,1,Brass);
            Label(Expedition.Perks[id]+"  •  за ранг",22,611,346,48,15,Parchment,TextAnchor.MiddleLeft);
            string caption=rank==3?"ГОТОВО":price==0?"С УРОВНЯ "+Expedition.RoomLevel(id,rank+1):
                g.Coins<price?"НЕ ХВАТАЕТ  ● "+Money(price-g.Coins):"УЛУЧШИТЬ  ● "+Money(price);
            Button(caption,19,669,352,59,Orange,()=>{
                if(g.Read("room"+id)==rank)g.Buy(id,false);
            },16,price>0 && price<=g.Coins && rank<3);
        }

        void Shelter(ZSRGame g)
        {
            LoftHeader(g,false);
            void Room(string title,int room,int x,int y,int w,int h,bool below,Action visit)
            {
                bool open=ZSRApartmentPlan.Present(room,g.ClearedLevel);
                var hit=ButtonSurface(title,x,y,w,h,Cyan,visit,open);
                hit.targetGraphic.color=Color.clear;
                int top=below?h-23:0;
                Block("room plaque",0,top,w,open?23:45,LoftGlass,hit.transform);
                Block("room light",0,top,2,open?23:45,open?Gold:Brass,hit.transform);
                ButtonCaption(title,3,top,w-5,23,11,open?Parchment:TextMuted,TextAnchor.MiddleCenter,hit.transform);
                if(!open)
                {
                    int at=room==2?Expedition.MedicAt:Expedition.MechanicAt;
                    ButtonCaption("ПОСЛЕ УР. "+at,0,top+21,w,21,12,Gold,TextAnchor.MiddleCenter,hit.transform);
                }
            }
            Room("МЕДПУНКТ",2,23,98,125,119,false,g.GoItems);
            Room("МАСТЕРСКАЯ",3,163,98,133,119,false,()=>OpenWorkshop(false));
            Room(g.SelectedHero==1?"КОМНАТА ЕВЫ":"КОМНАТА МАКСА",0,12,229,109,110,true,g.GoHeroes);
            Room("РАЦИЯ  •  ЖУРНАЛ",1,263,219,112,120,true,()=>OpenJournal(g,JournalSection.Chronicle));
            Room("УРОВНИ",0,151,237,82,100,false,g.GoLevels);

            for(int i=0;i<2;i++)
            {
                int hero=i,x=6+192*i;
                bool selected=g.SelectedHero==hero;
                string name=hero==0?"МАКС":"ЕВА";
                var card=ButtonSurface(name,x,555,186,60,Cyan,()=>{g.SelectHero(hero);Complete(g,HeroLesson);});
                card.targetGraphic.color=Color.clear;
                Block("hero inset",0,0,186,60,selected?new Color(.205f,.139f,.083f):LoftGlass,card.transform);
                Block("selected hero",0,0,2,60,selected?Gold:Brass,card.transform);
                Image(Resources.Load<Texture2D>("UI/dialogue_face_"+(hero==0?"max":"eva")),5,5,50,50,true,card.transform);
                ButtonCaption(name,62,6,59,25,15,selected?Gold:Parchment,TextAnchor.MiddleLeft,card.transform);
                int hp=ZSRLevelPlan.HeroHealth(hero,g.Read("room1"));
                Label(hp+" HP",121,6,57,25,12,Parchment,TextAnchor.MiddleRight,true,card.transform);
                for(int n=0;n<5;n++)Block("health",62+24*n,37,21,6,Green,card.transform);
            }
            var portraits=Resources.Load<Texture2D>("UI/crew");
            void Resident(int x,bool doctor,int at,string name,string skill)
            {
                bool here=ZSRApartmentPlan.Present(doctor?2:3,g.ClearedLevel);
                Block("survivor",x,620,186,62,LoftGlass);
                CrewPortrait(portraits,doctor,here,x+5,626,50);
                ButtonCaption(name,x+60,622,50,21,ZSRLocale.Code=="ru"?13:11,here?Parchment:TextMuted,TextAnchor.MiddleLeft,content);
                Label(here?skill:"После победы на ур. "+at,x+61,643,121,36,11,here?Parchment:TextMuted,TextAnchor.MiddleLeft,false);
                if(!here)return;
                int count=ZSRChronicle.MemoryCount(doctor,g.ClearedLevel);
                if(count==0)return;
                var talk=ButtonSurface(doctor?"БЕСЕДЫ С ЛИДОЙ":"БЕСЕДЫ С СЕМЁНОМ",x,620,186,62,Cyan,()=>{
                    talkingToMedic=doctor;
                    memoryIndex=count-1;
                    baseTab=ConversationTab;
                });
                talk.targetGraphic.color=Color.clear;
                string talks=ZSRLocale.Text("БЕСЕДЫ")+" "+count;
                ButtonCaption(talks,110,1,73,22,ZSRLocale.Code=="ru"?10:9,
                    Gold,TextAnchor.MiddleRight,talk.transform);
            }
            Resident(6,true,Expedition.MedicAt,"ЛИДА","Аптечка лечит на 10 HP больше");
            Resident(198,false,Expedition.MechanicAt,"СЕМЁН","Скидка 10% на модули оружия");
            if(NextLesson(g) is Intro.Shelter or Intro.Third)
            {
                Complete(g,ShelterLesson);
                HudFrame("Apartment tip",9,351,372,151,Brass);
                Label("После уровня 25 Лида откроет медпункт, после 115-го Семён поможет с оружием. Пока здесь только вы.",
                    21,355,348,89,15,Parchment,TextAnchor.MiddleLeft);
                Button("ПРОПУСТИТЬ",21,448,145,46,Cyan,()=>g.SaveLessons(-1),12);
                firstButton=Button("УРОВЕНЬ 3",175,448,193,46,Orange,()=>VisitLesson(g,Intro.Third),15);
                return;
            }
            Button("В ЗАБЕГ",8,688,374,56,Orange,()=>g.Launch(Route.Campaign),22);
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

        string ModuleBenefit(ZSRGame g,WeaponType gun,int id,int mask,int tier)
        {
            var data=ZSRWeaponProfile.For(gun);
            int next=Math.Min(3,tier+1);
            int after=mask | (1<<(id+(next-1)*8));
            string Value(int a,int b)=>tier==3 ? a.ToString() : a+"  →  "+b;
            if(id==1)
            {
                int count=Expedition.Magazine(data.Magazine,mask);
                return (tier==3?"В магазине ":"Магазин   ")+Value(count,Expedition.Magazine(data.Magazine,after))+" патр.";
            }
            if(id==2)
                return "Отрыв от орды  +"+(next*.25f).ToString("0.##",Russian)+" м/с";
            if(id==4)
            {
                int raw=data.Damage(g.WeaponLevelFor(gun));
                int Damage(int bits)=>Mathf.RoundToInt(raw*Expedition.DamageScale(g.Read("room0"),bits));
                return "Урон   "+Value(Damage(mask),Damage(after))+"  (+"+Expedition.ModulePercent(id,next)+"%)";
            }
            string what=id switch { 0 or 7=>"Критический шанс",3=>"Снижение отдачи",5=>"Урон по броне",_=>"Сокращение перезарядки" };
            return what+"   "+Value(Expedition.ModulePercent(id,tier),Expedition.ModulePercent(id,next))+"%";
        }

        void Workshop(ZSRGame g)
        {
            var gun=workshopFromArsenal?inspectedWeapon:g.Weapon;
            BaseHeader(g,"МАСТЕРСКАЯ",WeaponNames[(int)gun],()=>{
                if(workshopFromArsenal) g.GoArsenal();
                else baseTab=0;
            });
            int mask=g.Modules(gun);
            HudFrame("Workbench",12,91,366,184,HudRim);
            Image(ChapterSky(g.Chapter),14,93,362,180,true,alpha:.67f);
            FittedWeapon(gun,mask,selectedMod,97);
            bool preview=(mask&(1<<selectedMod))==0;
            Block("workbench rail",14,238,362,35,HudGlass);
            Label(preview?"ПРИМЕРКА":Expedition.Rarity[Math.Min(5,Expedition.BitCount(mask))],24,238,211,35,14,Gold,TextAnchor.MiddleLeft);
            Label("Установлено  "+Expedition.BitCount(mask)+" / 8",225,238,139,35,12,Color.white,TextAnchor.MiddleRight);
            for(int i=0;i<8;i++)
            {
                int n=i, tier=Expedition.Tier(mask,i);
                bool selected=i==selectedMod;
                var cell=ButtonSurface(Expedition.Mods[i],12+(i%4)*93,286+105*(i/4),87,99,Cyan,
                    ()=>selectedMod=n,skinTint:selected?Orange:tier>0?Cyan:HudRim);
                Block("tray inset panel",selected?3:2,selected?3:2,selected?81:83,selected?93:95,selected?PanelLight:HudGlass,cell.transform);
                Image(Resources.Load<Texture2D>("UI/mod_"+i),6,4,75,67,false,cell.transform);
                ButtonCaption(Expedition.Mods[i],1,67,85,27,11,selected?Gold:Color.white,TextAnchor.MiddleCenter,cell.transform);
                for(int j=0;j<3;j++)
                    Block("module tier",15+20*j,91,17,3,j<tier?(tier==3?Gold:Cyan):HudRim,cell.transform);
            }
            int id=selectedMod, rank=Expedition.Tier(mask,id);
            int next=rank+1,cost=g.ModuleQuote(gun,id,next);
            bool fitted=rank==3;
            HudFrame("Specification",12,501,366,154,HudRim);
            HudCaption(Expedition.Mods[id].ToUpperInvariant(),26,511,260,34,20,TextAnchor.MiddleLeft,content);
            Label("РАНГ "+rank+" / 3",280,511,79,34,12,Gold,TextAnchor.MiddleRight);
            Label(ModuleBenefit(g,gun,id,mask,rank),26,549,337,40,16,Color.white,TextAnchor.MiddleLeft,false);
            string hint=fitted?"Уже на оружии":cost==0?"Станет доступно на ур. "+Expedition.ModuleAt(id,g.WeaponUnlockLevel(gun),next):
                g.Coins<cost?"Не хватает "+Money(cost-g.Coins)+" мон.":
                g.ClearedLevel>=Expedition.MechanicAt?"Семён уже вычел 10% из цены":"Установка только на выбранное оружие";
            Label(hint,26,596,337,40,14,TextMuted,TextAnchor.MiddleLeft,false);
            Button(fitted?"УСТАНОВЛЕНО":cost==0?"ЗАКРЫТО":(rank==0?"УСТАНОВИТЬ   •   ":"УЛУЧШИТЬ  ● ")+Money(cost)+" мон.",
                13,670,364,66,Orange,()=>g.FitModule(gun,id,next),19,cost>0 && cost<=g.Coins);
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
            if(baseTab==9){RoomPlan(g);return;}
            BaseHeader(g,"УБЕЖИЩЕ","ЭТАЖ 17",()=>baseTab=0);
            Button("Комнаты",13,97,116,49,baseTab==9?Orange:Cyan,()=>baseTab=9,14);
            Button("Набор",137,97,116,49,baseTab==2?Orange:Cyan,()=>baseTab=2,14);
            Button("Опции",261,97,116,49,baseTab==7?Orange:Cyan,()=>baseTab=7,14);
            Button("Журнал",13,154,178,48,Cyan,()=>OpenJournal(g, JournalSection.Bestiary),14);
            Button("Оружие",199,154,178,48,Cyan,()=>OpenWorkshop(false),14);
            HudFrame("Operations",10,214,370,527,HudRim);
            if(baseTab==2)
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
            pursuitPressure=Bar("horde proximity",142,y+21,230,2,Orange);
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
                pursuitPressure.Set(Mathf.Clamp01((15-gap)/15f));
            }
            int message=r.radioTime>0 && live && (uint)r.radio < Expedition.RadioCount ? r.radio:-1;
            // This caption uses no event index or voice slot. Keep it off
            // warning frames, and never advance it on a separate UI clock.
            string signal = live && r.Campaign && g.Elapsed >= 2.7f && g.Elapsed < 6.7f &&
                message < 0 && r.eventKind < 0 && !boss && !acidThreat &&
                g.CurrentNoticePriority == ZSRNoticePriority.Status && g.CurrentNotice.Length == 0
                ? ZSRStory.Partner(g.Level, r.finalRoute) : null;
            if (signal != null) message = Expedition.RadioCount;
            if (message >= 0 && radioHasBossRow != boss)
            {
                radioHasBossRow = boss;
                radioPanel.anchoredPosition = new Vector2(24, -RadioTop(radioHasBossRow));
            }
            if(message!=previousRadio)
            {
                previousRadio=message;
                radioPanel.gameObject.SetActive(message>=0);
                if(message>=0)radioText.text=ZSRLocale.Text(signal ?? Expedition.PartnerCall(g.SelectedHero,message));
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
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
            bool offerDouble=victory && g.Payout>0 && g.AdsOnline;
#else
            const bool offerDouble=false;
#endif
            float y = ModalDark(offerDouble?502:444);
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
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
            if(offerDouble) {DoubleButton(g,y+255);y+=58;}
#endif
            if (tour && (victory || expired))
                Button(expired || run.FinalStage ? "НОВАЯ СЕРИЯ" : "СЛЕДУЮЩИЙ ЭТАП", 30, y+265, 330, 62, Orange, LeaveResult(g,()=>Routes(true)));
            else Button("ПОВТОРИТЬ",30,y+265,330,62,Orange,g.Retry);
            Button("РЕЖИМЫ",30,y+346,158,56,Cyan,LeaveResult(g,()=>Routes(false)),15);
            Button("В МЕНЮ",202,y+346,158,56,Cyan,LeaveResult(g,g.GoMenu),15);
        }
    }
}
