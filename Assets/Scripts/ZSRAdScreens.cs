#if UNITY_ANDROID || UNITY_EDITOR || ZSR_AD_TEST
using System;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRInterface
    {
#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
        int giftDayShown;
        internal void RedrawAds() => Invalidate();

        void GiftScreen(ZSRGame g)
        {
            giftDayShown=Expedition.Day;
            int step=g.GiftStep;
            bool available=g.GiftAvailable;
            if(ZSRAdPolicy.Units(UnityEngine.Debug.isDebugBuild)==ZSRAdPolicy.Demo)
                Label("YANDEX  •  TEST",30,90,330,38,16,Gold);
            DrawGift(step,available,g.Ads.Ready(Placement.Gift),g.AdError,()=>g.RequestAd(Placement.Gift),()=>g.GiftOpen=false);
        }
        void RescueScreen(ZSRGame g) => DrawRescue(g.Ads.Ready(Placement.Rescue),()=>g.RequestAd(Placement.Rescue),g.DeclineRescue);
        void DoubleButton(ZSRGame g,float y) =>
            DrawDouble(y,g.Payout,g.Ads.Ready(Placement.Double),g.Ads.Doubled,g.AdError,()=>g.RequestAd(Placement.Double));
#endif
        void DrawGift(int step,bool available,bool ready,bool error,Action watch,Action back)
        {
            int picked=available ? step : (step+6)%7;
            HudFrame("Supply",12,142,366,544,HudRim);
            HudCaption("ЗАПАСЫ НА НЕДЕЛЮ",23,159,344,43,22,UnityEngine.TextAnchor.MiddleCenter,content);
            Label("Пропуск дня сохраняет прогресс",27,204,336,38,14,TextMuted);
            for(int i=0;i<7;i++)
            {
                int x=i<4?25+i*86:68+(i-4)*86, y=i<4?252:349;
                HudFrame("Supply day",x,y,80,89,i==picked?Gold:HudRim);
                Label((i+1).ToString(),x+5,y+2,70,21,13,i==picked?Gold:TextMuted);
                Icon(Symbol.Coin,x+24,y+24,32,Gold);
                Label(Money(ZSRAdPolicy.Gift(i)),x+3,y+58,74,27,15,i==picked?Gold:UnityEngine.Color.white);
            }
            Label(!available?"Сегодня получено":error?"Просмотр не завершён":
                ready?"Награда за просмотр":"Реклама пока недоступна",24,449,342,36,14,TextMuted);
            Button((available?ZSRLocale.Text("РЕКЛАМА")+"   ":"")+"+"+Money(ZSRAdPolicy.Gift(picked)),
                29,495,332,63,Orange,watch,18,available && ready);
            Button("В МЕНЮ",29,579,332,54,Cyan,back,16);
        }

        void DrawRescue(bool ready,Action watch,Action decline)
        {
            float y=ModalDark(303);
            HudCaption("ВЫ РАНЕНЫ",30,y+22,330,43,24,UnityEngine.TextAnchor.MiddleCenter,content);
            Label("60% HP, полный магазин и щит на 3 с",34,y+70,322,54,15,Gold);
            Button("ПРОДОЛЖИТЬ ЗА РЕКЛАМУ",35,y+134,320,63,Orange,watch,16,ready);
            Button("ЗАВЕРШИТЬ ЗАБЕГ",35,y+215,320,54,Cyan,decline,15);
        }

        void DrawDouble(float y,int payout,bool ready,bool doubled,bool error,Action watch)
        {
            string caption=doubled ? ZSRLocale.Text("ПОЛУЧЕНО") :
                ready ? ZSRLocale.Text("РЕКЛАМА")+"   ×2" :
                ZSRLocale.Text(error?"Просмотр не завершён":"Реклама пока недоступна");
            if(ready || doubled)caption+="   +"+Money(payout);
            Button(caption,39,y,312,48,Cyan,watch,14,ready && !doubled);
        }

#if UNITY_EDITOR
        // Isolated UI rehearsal. No SDK calls, run mutations, or PlayerPrefs writes.
        int demoPage,demoCoins,demoStep;
        void DemoScreen(ZSRGame g)
        {
            void Back()=>demoPage=1;
            void Open(int page)=>demoPage=page;
            void Exit()=>demoPage=0;
            if(demoPage==2)DrawGift(demoStep,true,true,false,()=>Open(12),Exit);
            if(demoPage==3)DrawRescue(true,()=>Open(13),Back);
            HudCaption("ДЕМО РЕКЛАМЫ",15,15,360,40,22,UnityEngine.TextAnchor.MiddleCenter,content);
            Label("Без сети и сохранения",15,57,360,31,15,Gold);
            if(demoPage==1)
            {
                Label("Монеты  +"+Money(demoCoins),20,104,350,42,18,Gold);
                string[] titles={"ПОДАРОК","ПРОДОЛЖИТЬ ЗА РЕКЛАМУ","УДВОИТЬ МОНЕТЫ","МЕЖДУ УРОВНЯМИ","БАННЕР"};
                for(int i=0;i<titles.Length;i++)
                {
                    int page=i+2;
                    Button(titles[i],28,171+i*83,334,65,i==0?Orange:Cyan,()=>Open(page),16);
                }
                Button("В МЕНЮ",28,661,334,55,Cyan,Exit,16);
                return;
            }
            if(demoPage==4)
            {
                HudFrame("payout panel",22,276,346,180,HudRim);
                HudCaption("ПОБЕДА",32,297,326,45,24,UnityEngine.TextAnchor.MiddleCenter,content);
                Label("Монеты  +500",32,347,326,48,18,Gold);
                DrawDouble(413,500,true,false,false,()=>Open(14));
            }
            if(demoPage==6)
            {
                HudFrame("banner",12,114,366,70,Gold);
                Label("БАННЕР",16,119,358,60,17,Gold);
                Label("Журнал  •  Уровни",16,216,358,54,18,TextMuted);
            }
            if(demoPage>=12 || demoPage==5)
            {
                bool inter=demoPage==5;
                HudFrame("demo",22,173,346,380,HudRim);
                Icon(Symbol.Coin,155,228,80,Gold);
                Label(inter?"МЕЖДУ УРОВНЯМИ":"Награда за просмотр",30,335,330,49,19,Gold);
                Button(inter?"ЗАКРЫТЬ":"ДОСМОТРЕТЬ",39,446,312,59,Orange,()=>{
                    if(demoPage==12){demoCoins+=ZSRAdPolicy.Gift(demoStep);demoStep=ZSRAdPolicy.Next(demoStep);}
                    if(demoPage==14)demoCoins+=500;
                    demoPage=demoPage==13?7:1;
                },16);
            }
            if(demoPage==7)Label("60% HP, полный магазин и щит на 3 с",29,310,332,96,18,Gold);
            Button("К СПИСКУ",28,735,334,52,Cyan,Back,15);
        }
#endif
    }
}
#endif
