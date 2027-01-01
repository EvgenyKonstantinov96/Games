using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace ZombieSurvivalRun
{
    // One invitation at a time. Never spend the player's money from a lesson.
    public sealed partial class ZSRInterface
    {
        const int Launch=1, Controls=2, HeroLesson=4, Rank=8, ToolsLesson=16, ShelterLesson=32,
            ModulesLesson=64, GatesLesson=128, Rifle=256, MedicLesson=512, WorkshopLesson=1024;
        bool showControls, handbook;
        Text coach;
        RectTransform coachPlate;
        int coachPhase;
        bool movedSideways;

        static bool ActiveLesson(ZSRGame g,int flag)
        {
#if UNITY_EDITOR
            if (g.IsTesting && !g.Training) return false;
#endif
            return (g.Lessons & flag)!=flag;
        }

        static void Complete(ZSRGame g,int flag)
        {
            if(ActiveLesson(g,flag)) g.SaveLessons(g.Lessons|flag);
        }

        static int NextLesson(ZSRGame g)
        {
            int bits=g.Lessons;
            if(bits<0)return 0;
            if(g.ClearedLevel==0)return Launch;
            if((bits&HeroLesson)==0)return HeroLesson;
            if((bits&Rifle)==0 && g.Weapon!=WeaponType.Rifle && g.WeaponLevelUnlocked(WeaponType.Rifle))return Rifle;
            if((bits&MedicLesson)==0 && g.ClearedLevel>=Expedition.MedicAt)return MedicLesson;
            if((bits&WorkshopLesson)==0 && g.ClearedLevel>=Expedition.MechanicAt)return WorkshopLesson;
            int rank=g.WeaponLevel;
            if((bits&Rank)==0 && rank<ZSRGame.MaxUpgradeLevel && g.Coins>=g.UpgradeCost &&
                g.UnlockedLevel>=ZSRLevelPlan.WeaponRankLevel(g.WeaponUnlockLevel(g.Weapon),rank+1))return Rank;
            if((bits&ToolsLesson)==0 && g.ClearedLevel>=2)return ToolsLesson;
            if((bits&ShelterLesson)==0 && g.ClearedLevel>=3)return ShelterLesson;
            if((bits&ModulesLesson)==0 && g.ClearedLevel>=4 && FirstModule(g)>=0)return ModulesLesson;
            if((bits&GatesLesson)==0 && g.GateRank<Expedition.GateMax &&
                g.UnlockedLevel>=Expedition.NextGateLevel(g.GateRank) && g.Coins>=Expedition.GateCost(g.GateRank))return GatesLesson;
            return 0;
        }

        static int FirstModule(ZSRGame g)
        {
            int bits=g.ModMask;
            for(int i=0;i<8;i++)
            {
                int price=g.ModuleQuote(g.Weapon,i,Expedition.Tier(bits,i)+1);
                if(price>0 && price<=g.Coins)return i;
            }
            return -1;
        }

        static string LessonText(int id)=>id switch
        {
            Launch=>"Здесь начинается путь. Нажми «Играть» и пройди первый уровень.",
            HeroLesson=>"Выбери героя. У Макса больше здоровья, Ева стреляет быстрее.",
            Rank=>"Монет хватает на новый ранг. В арсенале сравни урон до и после улучшения.",
            ToolsLesson=>"Аптечка вернёт здоровье. Граната заденет группу, а дрон прикроет тебя.",
            ShelterLesson=>"Загляни в убежище. Включи план комнат и нажми на метку, чтобы увидеть её бонус.",
            ModulesLesson=>"Примерь модуль. У каждого оружия свои детали и три ступени улучшения.",
            GatesLesson=>"Выбери ворота на дороге. В меню бонусов уже можно усилить их действие.",
            Rifle=>"Автомат доступен бесплатно. Выбери его и нажми «Взять в забег».",
            MedicLesson=>"Лида в медпункте. Теперь каждая аптечка восстанавливает на 10 HP больше.",
            _=>"Семён в мастерской. Установка и улучшение модулей теперь дешевле на 10%."
        };

        void VisitLesson(ZSRGame g,int id)
        {
            if(id==Launch)return;
            if(g.State==ZSRState.Victory)g.GoMenu();
            if(id==HeroLesson)g.GoHeroes();
            else if(id==Rank || id==Rifle)
            {
                g.GoArsenal();
                if(id==Rifle) inspectRifle=true;
            }
            else if(id==ToolsLesson)g.GoItems();
            else if(id==GatesLesson)g.GoBonuses();
            else
            {
                if(id==ModulesLesson){ OpenWorkshop(false);selectedMod=Math.Max(0,FirstModule(g)); }
                else baseTab=0;
                g.EnterBase();
            }
            if(id!=Rank && id!=HeroLesson && id!=Rifle) Complete(g,id);
        }
        bool inspectRifle;

        void HomeLesson(ZSRGame g)
        {
            Button("ОБУЧЕНИЕ",155,79,161,44,Cyan,()=>handbook=true,14);
            int id=NextLesson(g);
            if(id==0 || !ActiveLesson(g,id) || (id==Launch && g.Level!=1))return;
            HudFrame("First steps",16,282,358,125,Gold);
            Label(LessonText(id),30,287,330,61,15,Color.white,TextAnchor.MiddleLeft);
            if(id==Launch)
            {
                Button("БЕЗ ПОДСКАЗОК",29,351,172,46,Cyan,()=>g.SaveLessons(-1),12);
                Button("К УРОВНЮ",210,351,151,46,Orange,()=>{ Complete(g,Launch);g.StartLevel(1); },13);
            }
            else
            {
                Button("ПРОПУСТИТЬ",29,351,155,46,Cyan,()=>Complete(g,id),12);
                Button("ПОКАЗАТЬ",193,351,168,46,Orange,()=>VisitLesson(g,id),14);
            }
        }

        void RewardLesson(ZSRGame g)
        {
            int id=NextLesson(g);
            if(id<=Launch || !ActiveLesson(g,id))return;
            // Keep the payout, diary, replay and next level controls untouched.
            HudFrame("New lesson",19,15,352,110,HudRim);
            Label(LessonText(id),30,17,330,56,14,Color.white);
            Button("ПРОПУСТИТЬ",29,74,152,44,Cyan,()=>Complete(g,id),12);
            Button("ПОКАЗАТЬ",188,74,173,44,Cyan,()=>VisitLesson(g,id),13);
        }

        void ControlsLesson(ZSRGame g)
        {
            bool briefing=g.State==ZSRState.Briefing;
            HudFrame("First run",14,104,362,611,HudRim);
            HudCaption("ПЕРВЫЙ ЗАБЕГ",28,120,334,47,24,TextAnchor.MiddleCenter,content);
            void Step(int i,string glyph,string text)
            {
                int y=181+99*i;
                Block("key panel",27,y,337,89,PanelLight);
                ButtonCaption(glyph,33,y+4,78,81,16,Gold,TextAnchor.MiddleCenter,content);
                Label(text,115,y+3,239,83,14,Color.white,TextAnchor.MiddleLeft,false);
            }
            Step(0,"A / D","Веди пальцем в сторону или удерживай A / D. Отпусти, чтобы остановить смещение.");
            Step(1,"W / S","Свайп вверх или W — рывок. Вниз или S — замедление. Следи за шкалой восстановления.");
            Step(2,"×2 / HP","Огонь автоматический. Выбери полосу с нужным бонусом и обойди красные метки.");
            Step(3,"Q","Уклонения и убийства заряжают навык. Нажми его значок или Q. Предметы — 1, 2, 3.");
#if UNITY_EDITOR
            if(!briefing)
                Button(g.Training?"ВЕРНУТЬ ПРОФИЛЬ":"ПРОЙТИ С УРОВНЯ 1",28,49,334,47,Orange,()=>{
                    g.ToggleTraining();handbook=false;levelPage=g.Plan.Sector;
                },15);
#endif
            if(briefing)
            {
                Button("НАЧАТЬ ЗАБЕГ",28,586,334,60,Orange,()=>{
                    Complete(g,Launch|Controls); showControls=false; g.AdvanceDialogue();
                },19);
                Button("В МЕНЮ",28,653,334,46,Cyan,g.GoMenu,14);
            }
            else
            {
                Button("ПОДСКАЗКИ СНАЧАЛА",28,586,334,55,Orange,()=>{
                    g.SaveLessons(0); handbook=false;
                },15);
                Button("БЕЗ ПОДСКАЗОК",28,651,190,49,Cyan,()=>{g.SaveLessons(-1);handbook=false;},12);
                Button("ЗАКРЫТЬ",226,651,136,49,Cyan,()=>handbook=false,13);
            }
            if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(firstButton.gameObject);
        }

        void CreateCoach(ZSRGame g)
        {
            coach=null;
            if(!g.Run.Campaign || g.Level>3 || g.ClearedLevel>=g.Level || g.Lessons<0 || !g.IsRunning)return;
#if UNITY_EDITOR
            if(g.IsTesting && !g.Training)return;
#endif
            coachPlate=HudFrame("Field lesson",33,147,324,49,HudRim);
            coach=Label("",7,1,310,47,14,Color.white,parent:coachPlate);
            coachPhase=-2;
            movedSideways=false;
        }

        void UpdateCoach(ZSRGame g,bool danger)
        {
            int phase=-1;
            movedSideways|=Mathf.Abs(g.Hero.PositionX)>.42f;
            // previousRadio includes the story lines without a radio event.
            if(!danger && previousRadio<0 && g.CurrentNoticePriority==ZSRNoticePriority.Status && g.Run.radioTime<=0 &&
                g.Run.eventKind<0 && g.Elapsed<11)
            {
                if(g.Level==1)
                {
                    bool steering=g.Elapsed<2f || (!movedSideways && g.Elapsed<5f);
                    phase=steering?0:g.Elapsed<8.6f?1:2;
                }
                else if(g.Elapsed>=6.8f)phase=g.Level==2?3:4;
            }
            if(phase==coachPhase)return;
            coachPhase=phase;
            coachPlate.gameObject.SetActive(phase>=0);
            if(phase>=0)coach.text=ZSRLocale.Text(phase switch {
                0=>"Сместись в сторону пальцем или клавишами A / D",
                1=>"Держись напротив цели. Герой стреляет сам.",
                2=>"Выбери ворота. ×2 — урон, HP — здоровье.",
                3=>"Попробуй рывок вверх или W. Вниз или S — замедление.",
                _=>"Ранен? Нажми аптечку или 1. При полном HP она не тратится."
            });
        }
    }
}
