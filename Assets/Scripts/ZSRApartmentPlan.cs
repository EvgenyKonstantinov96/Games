using System;

namespace ZombieSurvivalRun
{
    // A single frame in portrait UI coordinates. Floor17 is 1145 x 1374.
    // Metres on the floor, UVs measured from the lower left of that frame.
    internal static class ZSRApartmentPlan
    {
        internal const int ViewWidth = 380, ViewHeight = 456;
        internal const float Width = 10.6f, Pitch = 43f;
        internal const float Height = Width * ViewHeight / ViewWidth;
        // UV boundaries of the two recessed work bays. The shared hall,
        // radio and windows stay lit even before either recruit arrives.
        internal const float Partition = .705f, Divider = .397f;
        internal static readonly float FloorScale = MathF.Sin(Pitch * MathF.PI / 180f) / Height;
        internal static float FloorZ(float v) => (v - .5f) / FloorScale;
        // Registered to the clear strips in front of the map, radio, clinic
        // and workbench. Depth is the floor contact, not the top of a desk.
        internal static float CentreX(int room) => Width * ((room switch
            { 0=>.498f, 1=>.807f, 2=>.256f, _=>.575f })-.5f);
        static float DeskZ(int room) => FloorZ(room switch
            { 0=>.483f, 1=>.611f, 2=>.755f, _=>.74f });
        static float Reach(int room) => room switch
            { 0=>1.14f, 1=>1.03f, 2=>1.04f, _=>1.88f };

        internal static bool Present(int room, int cleared) => room switch
        {
            0 or 1 => true, 2 => cleared >= Expedition.MedicAt, 3 => cleared >= Expedition.MechanicAt, _ => false
        };

        // Each person walks between two usable work stations, turns in place,
        // pauses and works. Derivatives of distance and yaw vanish at the stops.
        internal readonly struct Pose
        {
            internal readonly float X,Z,Yaw,Walk,Stride,Work,Look;
            internal Pose(float x,float z,float yaw,float walk,float stride,float work,float look)
                => (X,Z,Yaw,Walk,Stride,Work,Look)=(x,z,yaw,walk,stride,work,look);
        }
        static float Ease(float t)
        {
            t = Math.Clamp(t,0f,1f);
            return t*t*(3f-2f*t);
        }
        internal static Pose Activity(int room,float seconds,bool detailed = true)
        {
            float hold = 3.4f + room*.52f;
            // Each resident has a different pace, even when two walks overlap.
            float span=detailed ? Reach(room) : 1.90f;
            float travel = (.36f+span*(.94f+room*.048f));
            const float turn=.86f, shoulder=.36f;
            float half = hold+2*turn+travel;
            float t=(seconds + room*3.86f)%(2*half);
            bool back=t>=half;
            if(back)t-=half;
            float x = detailed ? CentreX(room) : (room%2==0 ? -2.69f : 2.69f);
            float z = detailed ? DeskZ(room) : (room<2 ? -2.58f : 2.22f);
            float step=t-hold-turn;
            float walk=Ease(step/shoulder)*Ease((travel-step)/shoulder);
            // Integrate the same eased speed that drives the walk clip.
            float edge=Math.Clamp(Math.Min(step,travel-step),0,travel*.5f);
            float u=Math.Min(1,edge/shoulder);
            float d=(edge>shoulder ? edge-.5f*shoulder : shoulder*u*u*u*(1-.5f*u))/(travel-shoulder);
            if(step>travel*.5f)d=1f-d;
            float sign=back?-1f:1f;
            // Eyes lead the shoulders into the next task. Plant both feet before
            // reaching and return the gaze to neutral before changing sides.
            float Turn(float time) => sign*90f*(Ease((time+turn)/turn)-Ease((time-travel)/turn));
            float yaw=Turn(step);
            // Smooth weight transfer around the plant. Keep the same travelled
            // distance for clip timing, add a small curve away from the desk.
            if(detailed)z-=.07f*MathF.Sin(d*MathF.PI)*walk;
            float look=(Turn(step+.16f)-yaw)*.68f;
            float work=Ease(t/.5f)*Ease((hold-t-.16f)/.55f);
            // The same 34-frame walk as the campaign. Do not slide the boots by
            // forcing the end of the route onto an exact multiple of the clip.
            const float walkCycle=.80831f * (34f/30f);
            return new Pose(x+sign*(d-.5f)*span,z,yaw,walk,d*(span/walkCycle),work,look);
        }

        // Axis-aligned lengths, bottom Y, and optional yaw for cut timber, tools and notes.
        internal delegate void Part(float x,float y,float z,float width,float height,float depth,int rgb,float angle=0);
        internal static void Build(Part box,int cleared)
        {
            bool medic = Present(2, cleared), mechanic = Present(3, cleared);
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
            // Washable rugs and the shared walkway sit above the floor seams.
            for (int room=0;room<4;room++)
            {
                float x=(room%2==0?-1:1)*2.69f;
                float z=room<2?-2.58f:2.22f;
                int edge = room switch { 0=>0xb47948, 1=>0x678e95, 2=>0x43b7b4, _=>0xd09449 };
                box(x,.001f,z,3.54f,.005f,1.15f,edge);
                box(x,.006f,z,3.47f,.005f,1.08f,room==2?0x38656a:0x333944);
                for (int i=0;i<5;i++)
                    box(x-1.42f+i*.71f,.011f,z-.45f,.46f,.003f,.035f,edge);
                box(x,.011f,z+.46f,3.28f,.003f,.035f,edge);
            }
            // Warm little reading nook, folding stool, lamp and a route board.
            box(-2.54f,0,-4.19f,1.48f,.33f,.62f,oak);
            box(-2.54f,.33f,-4.19f,1.56f,.07f,.70f,0xc18951);
            box(-2.54f,.40f,-4.18f,1.12f,.018f,.51f,paper,3);
            box(-2.54f,.419f,-4.18f,1.02f,.01f,.075f,0x557c95,-12);
            box(-2.04f,0,-4.86f,.52f,.39f,.46f,slate,-8);
            // Lit edges, paper, cable troughs and individual book spines.
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*2.67f;
                for(int i=0;i<3;i++)
                {
                    float z=-1.24f+i*.064f;
                    box(x,.818f+i*.014f,z,.40f,.012f,.28f,i==0?iron:paper,side*(3+i*8));
                }
                for(int i=0;i<4;i++) box(x-1.5f+i,.80f,2.88f,.76f,.032f,.05f,side<0?cold:lamp);
                box(x,.04f,4.78f,4.4f,.12f,.24f,iron);
                box(x,.17f,4.78f,4.4f,.065f,.24f,brass);
                for(int i=0;i<8;i++)box(x-1.65f+i*.47f,.24f,4.8f,.087f,.46f,.16f,slate);
            }
            Keepsakes(box,cleared,false);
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

        // Keep the story souvenirs as physical objects. The illustrated room
        // already includes the workshop tool rack, revealed by its light.
        internal static void Keepsakes(Part add,int cleared,bool detailed=true)
        {
            const int iron=0x293443, slate=0x495667, brass=0xe79648, paper=0xe7d2ab,
                cold=0x78d6ed, lamp=0xffdb87, red=0xc64639, cream=0xc2cec5;
            float dx=0,dz=0,scale=1;
            void Place(float x,float y,float z,float u,float v,float size=1)
            {
                if(!detailed)return;
                scale=size;
                dx=(u-.5f)*Width-x*scale;
                // Place a keepsake at the requested screen UV but keep its true
                // depth. Otherwise the foreground actor can disappear behind it.
                dz=FloorZ(v)-scale*(z+y/MathF.Tan(Pitch*MathF.PI/180f));
            }
            void box(float x,float y,float z,float w,float h,float depth,int rgb,float yaw=0)
                => add(x*scale+dx,y*scale,z*scale+dz,w*scale,h*scale,depth*scale,rgb,yaw);
            Place(-2.54f,.43f,-4.18f,.477f,.276f);
            for(int i=0;i<10;i++)
            {
                bool reached=cleared >= (i+1)*100;
                if(detailed)box(-3.17f+i*.14f,.43f,-4.18f,.097f,.056f,.062f,reached?lamp:iron);
                else box(-3f+i*.102f,.43f,-4.18f-i*.020f+.095f,.071f,reached?.071f:.016f,.070f,reached?lamp:iron);
            }
            // The siblings bring a few things back. Nothing in here costs currency.
            if(cleared>=45)
            {
                Place(-3.78f,0.856f,-1.47f,.458f,.588f);
                box(-3.78f,.856f,-1.47f,.32f,.043f,.24f,brass,45);
                box(-3.99f,.854f,-1.47f,.13f,.043f,.13f,red,45);
                box(-3.68f,.9f,-1.46f,.048f,.018f,.048f,iron);
            }
            if(!detailed && Present(3,cleared))
            {
                // Semyon's pegboard with two spanners, fittings and a work light.
                box(3.21f,.81f,3.78f,2.38f,.84f,.07f,iron);
                for (int i=0;i<5;i++)
                {
                    int tint=i<2?cream:brass;
                    box(2.40f+i*.36f,1.01f,3.7f,.071f,.39f,.085f,tint);
                    box(2.40f+i*.36f,1.39f,3.7f,.19f,.065f,.085f,tint);
                }
                box(3.21f,1.65f,3.70f,2.4f,.055f,.16f,lamp);
            }
            if(cleared>=300)
            {
                Place(2.33f,0.815f,-1.64f,.851f,.677f);
                // Two tickets on the radio console.
                for (int i=0;i<2;i++)
                {
                    box(2.33f,.815f+i*.019f,-1.64f+i*.13f,.39f,.018f,.16f,paper,i*11);
                    box(2.22f,.833f+i*.019f,-1.64f+i*.13f,.06f,.012f,.12f,red);
                }
            }
            if(cleared>=625)
            {
                // Tuck a miniature cooler among the medicine bottles.
                Place(-3.48f,0f,0.68f,.221f,.835f,.41f);
                box(-3.48f,0,.68f,.64f,.70f,.68f,cream);
                box(-3.48f,.70f,.68f,.66f,.09f,.7f,0x358a97);
                for(int i=0;i<3;i++)box(-3.65f+i*.17f,.79f,.68f,.09f,.16f,.09f,cold);
            }
            if(cleared>=800)
            {
                // The fridge top is clear. Leave the counter and sink unobstructed.
                Place(4.79f,0f,-2.14f,.651f,.392f,.36f);
                box(4.79f,0,-2.14f,.70f,.81f,1.49f,iron);
                box(4.79f,.81f,-2.14f,.68f,.065f,1.47f,slate);
                for(int i=0;i<2;i++)
                {
                    box(4.79f,.88f,-2.51f+i*.70f,.49f,.071f,.49f,paper,45);
                    box(4.79f,.96f,-2.51f+i*.70f,.12f,.04f,.12f,iron);
                }
            }
            if(cleared>=900)
            {
                Place(1f,0.49f,-4.45f,.578f,.115f,.55f);
                // The red and white marker of the last safe mooring, in miniature.
                for(int i=0;i<5;i++) box(1,.49f+.14f*i,-4.45f,.56f-i*.08f,.14f,.56f-i*.08f,i%2==0?red:cream);
                box(1,1.19f,-4.45f,.15f,.18f,.15f,lamp);
            }
        }

        // Units relative to the authored Pack socket, like the rescue kit on a run.
        internal static void Insignia(Part box, int room)
        {
            if (room == 2)
            {
                box(0,-.071f,-.137f,.286f,.226f,.079f,0x8e2228);
                box(0,-.024f,-.179f,.19f,.044f,.017f,0xffeee0);
                box(0,-.092f,-.179f,.048f,.18f,.017f,0xffeee0);
                box(0,.122f,-.092f,.28f,.022f,.096f,0x59d5cb);
                box(0,.145f,-.092f,.079f,.012f,.089f,0xf5ebd8);
            }
            else if (room == 3)
            {
                box(0,-.056f,-.14f,.316f,.199f,.085f,0x423a33);
                for(int i=0;i<3;i++)
                {
                    float x=(i-1)*.085f;
                    box(x,.011f,-.19f,.042f,.18f,.037f,0xe89838);
                    box(x,.041f,-.19f,.05f,.033f,.045f,0x332929);
                    box(x,.19f,-.19f,.025f,.075f,.026f,0xa6c2ce);
                }
                box(0,-.017f,-.213f,.32f,.04f,.047f,0x9b5938);
            }
        }
    }
}
