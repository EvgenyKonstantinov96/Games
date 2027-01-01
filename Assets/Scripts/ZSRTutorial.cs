using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace ZombieSurvivalRun
{
    // One invitation at a time. Never spend the player's money from a lesson.
    public sealed partial class ZSRInterface
    {
        // Preserve the original save bits. A negative mask is a global opt-out.
        const int Launch=1, Controls=2, HeroLesson=4, Rank=8, ShelterLesson=32, ModesLesson=2048;
        enum Intro { None, Choose, First, Upgrade, Second, Shelter, Third, Modes }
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

        static bool LessonsEnabled(int flags) => flags>=0 && (flags & ModesLesson)==0;

        static Intro NextLesson(ZSRGame g)
        {
#if UNITY_EDITOR
            if (g.IsTesting && !g.Training) return Intro.None;
#endif
            int flags=g.Lessons;
            if(!LessonsEnabled(flags))return Intro.None;
            if(g.ClearedLevel==0)return (flags & HeroLesson)==0 ? Intro.Choose : Intro.First;
            if(g.ClearedLevel==1)
                return (flags & Rank)==0 && g.WeaponLevel==1 && g.Coins>=g.UpgradeCost
                    ? Intro.Upgrade : Intro.Second;
            if(g.ClearedLevel==2)return (flags & ShelterLesson)==0 ? Intro.Shelter : Intro.Third;
            return Intro.Modes;
        }

        static string Prompt(Intro step) => step switch
        {
            Intro.Choose=>"Макс и Ева остались одни. Помоги им вырваться из города. Сначала выбери героя.",
            Intro.First=>"Веди героя влево и вправо. Он стреляет сам. Доберись до конца дороги.",
            Intro.Upgrade=>"Монеты за забег уже на счету. На них можно усилить оружие и бонусы. Улучши пистолет в арсенале.",
            Intro.Second=>"Новые улучшения откроются с уровнями. На втором попробуй рывок и замедление.",
            Intro.Shelter=>"Макс и Ева забаррикадировали квартиру на 17-м этаже. Загляни в убежище.",
            Intro.Third=>"На третьем уровне появятся ползуны. Следи за дорогой и держи аптечку под рукой.",
            _=>"Хочешь сменить темп? Попробуй выживание или охоту на боссов. Кампания сохранится."
        };

        static string StepButton(Intro id) => id switch
        {
            Intro.Choose=>"ВЫБРАТЬ ГЕРОЯ", Intro.Upgrade=>"В АРСЕНАЛ",
            Intro.Shelter=>"В УБЕЖИЩЕ", Intro.Modes=>"К РЕЖИМАМ",
            Intro.Second=>"УРОВЕНЬ 2", Intro.Third=>"УРОВЕНЬ 3", _=>"К УРОВНЮ"
        };

        void VisitLesson(ZSRGame g,Intro id)
        {
            if(g.State==ZSRState.Victory)g.GoMenu();
            switch (id)
            {
                case Intro.Choose: g.GoHeroes(); break;
                case Intro.First: Complete(g,Launch|HeroLesson);g.StartLevel(1);break;
                case Intro.Upgrade: g.GoArsenal();break;
                case Intro.Second: g.StartLevel(2);break;
                case Intro.Shelter: baseTab=0;g.EnterBase();break;
                case Intro.Third: g.StartLevel(3);break;
                case Intro.Modes: g.OpenModes();break;
            }
        }

        void LessonCard(ZSRGame g,Intro id,bool victory)
        {
            int y=victory?2:278;
            HudFrame("First steps",16,y,358,128,Gold);
            Label(Prompt(id),29,y+5,332,70,15,Color.white,TextAnchor.MiddleLeft);
            Button("ПРОПУСТИТЬ",111,y+76,168,45,Cyan,()=>g.SaveLessons(-1),12);
        }

        void HomeLesson(ZSRGame g)
        {
            Button("?",264,79,54,44,Cyan,()=>handbook=true,21);
            var id=NextLesson(g);
            if(id!=Intro.None)LessonCard(g,id,false);
        }

        void RewardLesson(ZSRGame g)
        {
            var id=NextLesson(g);
            if(id!=Intro.None && !g.Replaying && g.Level==g.ClearedLevel)LessonCard(g,id,true);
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
                Button("ПРОПУСТИТЬ",28,653,161,46,Cyan,()=>{g.SaveLessons(-1);showControls=false;g.AdvanceDialogue();},13);
                Button("В МЕНЮ",200,653,162,46,Cyan,g.GoMenu,14);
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
