using System;

namespace ZombieSurvivalRun
{
    // Metres. The open south wall is nearest to the player. A single coloured
    // mesh holds the architecture, furniture, dressing and boarded windows.
    internal static class ZSRApartmentPlan
    {
        internal const float Width = 11.4f, Pitch = 55f, Centre = .60f;
        internal const int ViewWidth = 366, ViewHeight = 340;
        internal const float Height = Width * ViewHeight / ViewWidth;
        internal static bool Present(int room, int cleared) => room switch
        {
            0 or 1 => true, 2 => cleared >= Expedition.MedicAt, 3 => cleared >= Expedition.MechanicAt, _ => false
        };

        // Each person walks between two usable work stations, turns in place,
        // pauses and works. Derivatives of distance and yaw vanish at the stops.
        internal readonly struct Pose
        {
            internal readonly float X,Z,Yaw,Walk,Stride,Work;
            internal Pose(float x,float z,float yaw,float walk,float stride,float work)
                => (X,Z,Yaw,Walk,Stride,Work)=(x,z,yaw,walk,stride,work);
        }
        static float Ease(float t)
        {
            t = Math.Clamp(t,0f,1f);
            return t*t*(3f-2f*t);
        }
        internal static Pose Activity(int room,float seconds)
        {
            float hold = 3.4f + room*.52f;
            const float turn=.86f, travel=2.1f, shoulder=.36f;
            float half = hold+2*turn+travel;
            float t=(seconds + room*3.86f)%(2*half);
            bool back=t>=half;
            if(back)t-=half;
            float x= (room%2==0 ? -2.69f : 2.69f);
            float z= room<2 ? -2.58f : 2.22f;
            float step=t-hold-turn;
            float walk=Ease((step+.12f)/.43f)*Ease((travel-step+.12f)/.43f);
            // Integrate the same eased speed that drives the walk clip.
            float edge=Math.Clamp(Math.Min(step,travel-step),0,travel*.5f);
            float u=Math.Min(1,edge/shoulder);
            float d=(edge>shoulder ? edge-.5f*shoulder : shoulder*u*u*u*(1-.5f*u))/(travel-shoulder);
            if(step>travel*.5f)d=1f-d;
            float sign=back?-1f:1f;
            float yaw=sign*90f*(Ease((step+turn)/turn)-Ease((step-travel)/turn));
            float work=Ease(t/.5f)*Ease((hold-t)/.55f);
            return new Pose(x+sign*(d-.5f)*1.90f,z,yaw,walk,d*2f,work);
        }

        // Axis-aligned lengths, bottom Y, and optional yaw for cut timber, tools and notes.
        internal delegate void Part(float x,float y,float z,float width,float height,float depth,int rgb,float angle=0);
        internal static void Build(Part box,bool medic,bool mechanic)
        {
            const int iron=0x293443, slate=0x495667, brass=0xe79648, oak=0xa66642,
                paper=0xe7d2ab, cold=0x78d6ed, lamp=0xffdb87, red=0xc64639, cream=0xc2cec5;
            var random=new System.Random(17);
            void Plank(float x,float y,float z,float w,float h,float depth,float yaw=0)
                => box(x,y,z,w,h,depth,random.Next(2)==0?oak:0x815439,yaw);
            void Crate(float x,float z,float y=0)
            {
                Plank(x,y,z,.66f,.49f,.62f);
                for(int s=-1;s<=1;s+=2)box(x+.22f*s,y,z,.055f,.51f,.64f,iron);
                box(x,y+.28f,z-.32f,.21f,.085f,.02f,paper);
            }
            void Cot(float x,float z,int blanket)
            {
                box(x,0,z,1.12f,.29f,2.13f,iron);
                box(x,.29f,z,1.06f,.16f,2.05f,cream);
                box(x,.45f,z+.69f,.82f,.12f,.48f,paper,4);
                box(x,.45f,z-.32f,1.10f,.085f,1.41f,blanket);
                box(x,.535f,z+.33f,1.12f,.045f,.2f,slate);
            }
            void Desk(float x,float z,bool metal)
            {
                box(x,0,z,1.72f,.73f,.78f,metal?slate:0x543831);
                box(x,.73f,z,1.86f,.08f,.9f,metal?0x789399:oak);
                for(int i=0;i<3;i++)box(x-.5f,.14f+.20f*i,z-.40f,.38f,.04f,.035f,brass);
                box(x+.66f,.81f,z+.20f,.21f,.05f,.21f,iron);
                box(x+.66f,.86f,z+.20f,.045f,.49f,.04f,iron);
                box(x+.66f,1.31f,z+.15f,.34f,.09f,.25f,lamp);
                box(x+.66f,1.40f,z+.15f,.38f,.065f,.29f,iron);
            }
            void Radio(float x,float z)
            {
                box(x,.81f,z,.81f,.46f,.28f,iron);
                box(x,.91f,z-.15f,.69f,.28f,.03f,0x459caf);
                box(x,.96f,z-.18f,.43f,.045f,.01f,cold);
                box(x-.29f,1.27f,z,.025f,.43f,.025f,slate);
                for(int i=0;i<6;i++)box(x-.28f+i*.11f,.81f,z-.37f,.09f,.04f,.17f,i==0?red:slate);
            }
            box(0,-.31f,-.12f,10.82f,.29f,10.69f,iron);
            for(int j=0;j<20;j++)for(int i=0;i<10;i++)
            {
                float x=(i-4.5f)*1.06f,z=(j-9.5f)*.525f-.12f;
                int tint=j<10?(i<5?0x925c40:0x785442):(i<5?0x6a9698:0x596378);
                box(x,-.02f,z,1.05f,.02f,.516f,tint+0x010101*random.Next(16));
            }
            // Boarded city windows, wiring, radiator fins, low cutaway partitions.
            for(int s=-1;s<=1;s+=2)
            {
                float mid=2.67f*s;
                box(mid,0,5.12f,5.34f,1.99f,.19f,slate);
                box(mid,1.99f,5.12f,5.38f,.07f,.23f,0x9ca5ae);
                box(mid,.74f,5,3.8f,1.16f,.12f,iron);
                for(int k=-2;k<=2;k++)
                {
                    float x=mid+.74f*k;
                    box(x,.81f,4.92f,.65f,.97f,.04f,0x486598);
                    box(x,.81f,4.88f,.65f,.14f,.02f,0xef8753);
                    box(x,.81f,4.85f,.37f,.23f+.11f*random.Next(5),.05f,iron);
                    box(x,.94f,4.81f,.07f,.08f,.02f,lamp);
                }
                Plank(mid-.87f,.98f,4.78f,2.05f,.18f,.08f);
                Plank(mid+.7f,1.45f,4.78f,2.31f,.23f,.08f);
                box(5.3f*s,0,-.14f,.16f,1.08f,10.65f,iron);
                box(5.3f*s,1.08f,-.14f,.21f,.06f,10.65f,slate);
                box(mid,0,-5.37f,5.4f,.18f,.13f,iron);
                box(mid+s*.48f,0,-.23f,4.34f,.93f,.17f,slate);
                box(mid+s*.48f,.93f,-.23f,4.34f,.065f,.21f,0xaab3b5);
                box(0,0,3.6f*s-.1f,.18f,1.32f,3.55f,slate);
                box(0,1.32f,3.6f*s-.1f,.22f,.07f,3.55f,0xaab3b5);
                for(int n=0;n<3;n++)box(mid+.63f*s+n*.26f,1f,-.23f,.13f,.04f,.12f,n==1?lamp:iron);
                for(int n=0;n<6;n++)box(5.16f*s,.1f,-3.6f+n*.16f,.17f,.52f,.115f,slate);
            }
            // Leave passages between the front and back rooms.
            box(0,0,-.23f,.19f,.99f,1.1f,iron);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*2.69f;
                for(int j=0;j<2;j++)
                {
                    float z=j==0?-1.49f:3.34f;
                    Desk(x-.95f,z,j!=0);
                    Desk(x+.95f,z,j!=0);
                }
            }
            // Maps, route markers, a bunk and the second radio.
            box(-3.78f,.811f,-1.45f,1.04f,.015f,.62f,paper,-7);
            box(-3.73f,.83f,-1.42f,.77f,.013f,.064f,red,21);
            box(-1.85f,.811f,-1.38f,.8f,.17f,.41f,0x45513f);
            for(int i=0;i<4;i++)box(-2.2f+.18f*i,.981f,-1.37f,.086f,.05f,.37f,brass);
            Radio(1.63f,-1.34f);Radio(3.47f,-1.34f);
            Cot(-4.52f,-4.02f,0x435b6d);
            box(3.8f,0,-4.17f,2.25f,.37f,.88f,iron);
            box(3.8f,.37f,-4.54f,2.3f,.48f,.23f,0x366164);
            for(int i=0;i<3;i++)box(3.05f+i*.75f,.37f,-4.08f,.71f,.13f,.6f,0x588582);
            for(int i=0;i<3;i++)Crate(-.67f,-4.75f+i*.72f);
            Crate(-.67f,-4.75f,.49f);
            Crate(1,-4.45f);
            // Med bay, supply chests and signal cross.
            Cot(-4.64f,1.12f,0x2a8791);
            box(-2.65f,0,.53f,1.24f,.45f,.68f,cream);
            box(-2.65f,.45f,.53f,.52f,.026f,.16f,red);
            box(-2.65f,.45f,.53f,.16f,.026f,.52f,red);
            for(int i=0;i<(medic?10:3);i++)
            {
                float x=-4.22f+i%5*.19f+(i/5)*1.92f;
                box(x,.81f,3.42f,.135f,.14f+.047f*(i%3),.15f,i%3==0?red:cream);
            }
            if(medic)Radio(-1.85f,3.42f);
            // Workshop with vice, spare parts and rack of copper pipes.
            for(int i=0;i<5;i++)
            {
                box(2.6f+i*.23f,.05f,.71f,.16f,.24f,.95f,0xad6d46);
                box(2.6f+i*.23f,.05f,.33f,.175f,.27f,.09f,iron);
                box(4.95f,.19f,3.55f+i*.22f,.49f,1.13f,.12f,i%2==0?slate:brass);
            }
            for(int i=0;i<(mechanic?6:2);i++)
                box(1.11f+i*.175f,.81f,3.39f,.08f,.08f,.5f,i%2==0?iron:brass,6);
            box(3.42f,.81f,3.48f,.78f,.35f,.48f,red);
            box(3.42f,1.16f,3.48f,.79f,.05f,.5f,iron);
            Crate(4.55f,.41f);Crate(4.52f,1.11f);Crate(4.52f,.48f,.49f);
        }
    }
}
