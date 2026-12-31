#if (UNITY_ANDROID && !UNITY_EDITOR) || ZSR_AD_TEST
using System;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRInterface
    {
        int giftDayShown;
        internal void RedrawAds() => Invalidate();

        void GiftScreen(ZSRGame g)
        {
            giftDayShown=Expedition.Day;
            int step=g.GiftStep;
            bool available=g.GiftAvailable;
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
            Label(!available?"Сегодня получено":g.AdError?"Просмотр не завершён":
                g.Ads.Ready(Placement.Gift)?"Награда за просмотр":"Реклама пока недоступна",24,449,342,36,14,TextMuted);
            Button((available?ZSRLocale.Text("РЕКЛАМА")+"   ":"")+"+"+Money(ZSRAdPolicy.Gift(picked)),
                29,495,332,63,Orange,()=>g.RequestAd(Placement.Gift),18,available && g.Ads.Ready(Placement.Gift));
            Button("В МЕНЮ",29,579,332,54,Cyan,()=>g.GiftOpen=false,16);
        }

        void RescueScreen(ZSRGame g)
        {
            float y=ModalDark(303);
            HudCaption("ВЫ РАНЕНЫ",30,y+22,330,43,24,UnityEngine.TextAnchor.MiddleCenter,content);
            Label("60% HP, полный магазин и щит на 3 с",34,y+70,322,54,15,Gold);
            Button("ПРОДОЛЖИТЬ ЗА РЕКЛАМУ",35,y+134,320,63,Orange,()=>g.RequestAd(Placement.Rescue),
                16,g.Ads.Ready(Placement.Rescue));
            Button("ЗАВЕРШИТЬ ЗАБЕГ",35,y+215,320,54,Cyan,g.DeclineRescue,15);
        }

        void DoubleButton(ZSRGame g,float y)
        {
            bool ready=g.Ads.Ready(Placement.Double);
            string caption=g.Ads.Doubled ? ZSRLocale.Text("ПОЛУЧЕНО") :
                ready ? ZSRLocale.Text("РЕКЛАМА")+"   ×2" :
                ZSRLocale.Text(g.AdError?"Просмотр не завершён":"Реклама пока недоступна");
            if(ready || g.Ads.Doubled)caption+="   +"+Money(g.Payout);
            Button(caption,39,y,312,48,Cyan,()=>g.RequestAd(Placement.Double),14,ready && !g.Ads.Doubled);
        }
    }
}
#endif
