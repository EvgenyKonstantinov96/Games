using UnityEngine;
using static ZombieSurvivalRun.ZSRVisuals;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRGame
    {
        static readonly string[] Warnings = {
            "ОБВАЛ • СМЕНИ ПОЛОСУ","ВЕРТОЛЁТ ПАДАЕТ","ВЗРЫВ МАШИНЫ","ЗАСАДА У ОБОЧИНЫ",
            "БЛОКПОСТ","ВЫЖИВШИЙ • ВОЙДИ В ЗОНУ","РЫВОК У МАШИНЫ","ОРДА БЛИЗКО","ТЕМНОТА","СПРАВА +300 • ОРДА БЛИЖЕ"
        };
        Transform fieldRoot,marker,vehicle,rotorcraft,rotor,sentry,bot,rescueSign;
        ZSRBreach breach;
        readonly ZSRProductionArt[] pursuing=new ZSRProductionArt[3];
        readonly ZSRPursuit[] chase=new ZSRPursuit[3];
        ZombieType pursuitKind;
        readonly bool[] attempted=new bool[3];
        Light lamp;
        float fogBase,keyBase;
        bool blackout;
        bool HuntComplete()=>Run.route==Route.Hunt && Run.bosses>=3;
        bool Equipped(int tool)=>System.Array.IndexOf(Run.slots,tool)>=0;
        Strain VariantFor(int wave,int slot)
        {
            if(slot!=0 || (Level<12 && Run.Campaign) || wave%3!=1)return Strain.Normal;
            int available=Mathf.Clamp(1+Level/5+Run.stage,1,10);
            if (Run.Dark && (Run.Campaign || wave % 6 == 1)) return Strain.Shade;
            return (Strain)(1+(wave/3+Level+Run.WaveOffset)%available);
        }
        ZombieType WaveKind(int wave,int slot)
        {
            var strain=VariantFor(wave,slot);
            return strain==Strain.Normal ? Plan.WaveUnit(wave + Run.WaveOffset,slot,Run.Campaign).kind : VariantBody(strain);
        }

        void BeginField()
        {
            fogBase=RenderSettings.fogDensity;
            keyBase=chapterKey.intensity;
            blackout=false;
            if(fieldRoot==null)
            {
                fieldRoot=Pivot("Expedition",worldRoot.transform,Vector3.zero);
                marker=Pivot("Route target",fieldRoot,Vector3.zero);
                rescueSign=Pivot("Rescue beacon",marker,new Vector3(0,1.3f,0));
                var green=ToxicGlow;
                Box("Beacon housing",rescueSign,Vector3.zero,new Vector3(.9f,.9f,.075f),Gunmetal);
                for(int i=0;i<2;i++)
                    Box("Aid cross",rescueSign,Vector3.back*.05f,new Vector3(.7f,.17f,.042f),green,new Vector3(0,0,i*90));
                breach = new ZSRBreach(fieldRoot);
                vehicle=Pivot("Evacuation car",fieldRoot,Vector3.zero);
                MeshPart("track_wreck","Vehicle",vehicle,Vector3.zero,Vector3.one,ZSRTrackArt.Surface);
                rotorcraft=Pivot("Falling aircraft",fieldRoot,Vector3.zero);
                Sphere("Cabin",rotorcraft,Vector3.zero,new Vector3(1.7f,1.4f,3.3f),Olive);
                Sphere("Windscreen",rotorcraft,new Vector3(0,.13f,-.95f),new Vector3(1.52f,1.16f,1.65f),Glass);
                Beam("Boom",rotorcraft,Vector3.forward,Vector3.forward*4+Vector3.up*.6f,.37f,Steel);
                rotor=Pivot("Rotor",rotorcraft,Vector3.up*.94f);
                Cylinder("Rotor head",rotor,Vector3.zero,new Vector3(.35f,.13f,.35f),Steel);
                for(int i=0;i<2;i++)
                    Box("Blades",rotor,Vector3.zero,new Vector3(7,.05f,.18f),Gunmetal,new Vector3(0,90*i,0));
                Box("Tail fin",rotorcraft,new Vector3(0,.92f,3.83f),new Vector3(.12f,1.48f,.65f),Olive,new Vector3(24,0,0));
                Sphere("Tail beacon",rotorcraft,new Vector3(0,1.62f,4.12f),Vector3.one*.15f,RedGlow);
                Beam("Mast",rotorcraft,Vector3.up*.51f,Vector3.up*.94f,.16f,Steel);
                for(int i=-1;i<=1;i+=2)
                {
                    Box("Skid",rotorcraft,new Vector3(.68f*i,-.78f,0),new Vector3(.1f,.14f,3),Steel);
                    for(int j=-1;j<=1;j+=2)
                        Beam("Landing strut",rotorcraft,new Vector3(.32f*i,-.42f,.69f*j),
                            new Vector3(.68f*i,-.78f,.69f*j),.085f,Gunmetal);
                    Sphere("Navigation light",rotorcraft,new Vector3(.84f*i,.06f,0),Vector3.one*.14f,i<0?RedGlow:BlueGlow);
                }
                lamp=Pivot("Headlight",fieldRoot,Vector3.zero).gameObject.AddComponent<Light>();
                lamp.type=LightType.Spot;lamp.spotAngle=58;lamp.intensity=8;lamp.range=26;
                lamp.transform.localRotation=Quaternion.Euler(6,0,0);
                sentry=SupportModel(false);
                bot=SupportModel(true);
            }
            fieldRoot.gameObject.SetActive(true);
            HideEvent();
            sentry.gameObject.SetActive(false);
            bot.gameObject.SetActive(false);
            lamp.gameObject.SetActive(false);
            System.Array.Clear(chase,0,chase.Length);
            var kind = Run.Campaign ? Plan.CampaignEnemy(ZombieType.Runner) : ZombieType.Runner;
            // Keep the pursuit pool across retries, but never carry the runner
            // silhouette back into the opening mission (or the reverse).
            for(int i=0;i<pursuing.Length;i++)
            {
                if(pursuing[i]!=null) pursuing[i].gameObject.SetActive(false);
                if(kind==pursuitKind) continue;
                if(pursuing[i]!=null) Destroy(pursuing[i].gameObject);
                pursuing[i]=null;
                attempted[i]=false;
            }
            pursuitKind=kind;
            SetNight(Run.Dark);
        }
        Transform SupportModel(bool flying)
        {
            var t=Pivot(flying?"Escort":"Sentry",fieldRoot,Vector3.zero);
            Box("Housing",t,Vector3.zero,new Vector3(.42f,.27f,.43f),Gunmetal);
            Sphere("Sensor",t,new Vector3(0,.10f,-.2f),Vector3.one*.13f,BlueGlow);
            for(int i=-1;i<=1;i+=2)
            {
                Box("Barrel",t,new Vector3(i*.11f,0,.29f),new Vector3(.07f,.08f,.48f),Steel);
                if(flying) Cylinder("Thruster",t,new Vector3(i*.28f,0,0),new Vector3(.17f,.12f,.17f),BlueGlow);
                else Beam("Strut",t,Vector3.zero,new Vector3(i*.3f,-.84f,0),.09f,Steel);
            }
            return t;
        }
        void SetNight(bool dark)
        {
            if(blackout==dark)return;
            blackout=dark;
            SetRoadReflection(ZSRCampaignStyle.For(Chapter), dark);
            RenderSettings.fogDensity=dark?Mathf.Max(.048f,fogBase*2):fogBase;
            chapterKey.intensity=dark?keyBase*.38f:keyBase;
            lamp.gameObject.SetActive(dark);
        }
        void EndField()
        {
            packs.Clear();
            breach?.Reset();
            if(fieldRoot==null)return;
            SetNight(false);
            fieldRoot.gameObject.SetActive(false);
        }

        void FieldEvents(float dt)
        {
            SetNight(Run.Dark);

            if(sentry.gameObject.activeSelf!=(Run.turret>0))sentry.gameObject.SetActive(Run.turret>0);
            if(bot.gameObject.activeSelf!=(Run.robot>0))bot.gameObject.SetActive(Run.robot>0);
            if(Run.turret>0)sentry.position=new Vector3(Run.turretX,.85f,.25f);

            bool created=false;
            for(int i=0;i<pursuing.Length;i++)
            {
                if(!created && !attempted[i] && Run.gap<ZSRPursuit.Enter(i)+2)
                {
                    attempted[i]=true;
                    pursuing[i]=ZSRProductionArt.CreateZombie(fieldRoot,pursuitKind);
                    if(pursuing[i]!=null)
                    {
                        pursuing[i].PlayRun(.24f*i);
                        pursuing[i].gameObject.SetActive(false);
                    }
                    created=true;
                }
                var z=pursuing[i];
                if(z==null) continue;
                bool visible=chase[i].Step(i,Run.gap,Hero.PositionX,Elapsed,dt,out var at,out float yaw);
                if(visible) z.transform.SetPositionAndRotation(at,Quaternion.Euler(0,yaw,0));
                if(z.gameObject.activeSelf!=visible) z.gameObject.SetActive(visible);
                if(visible) z.Tick(true,Mathf.Clamp((1.21f+.045f*i)*PaceScale,.75f,1.75f));
            }
            if(packs.Count>0)
            {
                var call=packs.Dequeue();
                for(int i=-1;i<=1;i+=2)SpawnEnemy(Run.Campaign ? Plan.CampaignEnemy(call.kind) : call.kind,Mathf.Clamp(call.x+i*1.4f,-4,4),28*RunPaceMultiplier);
            }
            if(Run.route==Route.Hunt)
            {
                if(!BossAlive && Run.bosses<3 && Elapsed>=Run.nextEvent) SpawnEnemy(ZombieType.Boss,0,30);
                return;
            }
            if(Run.eventKind>=0 || Elapsed<Run.nextEvent || Elapsed>LevelLength-6)return;
            // Do not compete for a lane with the final boss's telegraph.
            if(IsBossLevel && Elapsed>LevelLength-22)return;
            // Preserve the actual start instant even on an uneven render frame.
            float overshoot=Mathf.Clamp(Elapsed-Run.nextEvent,0,dt);
            Run.nextEvent += Run.EventInterval;
            int k = Run.EventCode(Level);
            Run.events++;
            Run.radio=k;
            Run.radioTime=3;
            Run.eventKind=-1;
            Run.eventX=Plan.Roll(21,Run.events + Run.WaveOffset)>.5f?2.45f:-2.45f;
            string objective = Run.Campaign && Run.events==1 ? ZSRStory.Warning(Level, Run.finalRoute, k) : null;
            NotifyThreat(objective ?? Warnings[k],2.2f);
            if(k==3)CallPack(Run.eventX,ZombieType.Runner);
            else if(k==4)SpawnObstacle();
            else if(k==7)Run.gap=Mathf.Min(Run.gap,8);
            else if(k==8)Run.night=Mathf.Max(Run.night,8f);
            else
            {
                if(k==9)Run.eventX=2.45f;
                Run.eventKind=k;
                Run.eventTime=EventDuration+dt-overshoot;
                rescueSign.gameObject.SetActive(k==5);
                if (k <= 2)
                {
                    // Reserve the complete footprint, including the broken lip,
                    // against already spawned traffic. Future traffic respects it too.
                    float depth = AvailableTrafficDepth(Plan.Speed * EventDuration, field: true);
                    Run.eventStart = depth * DepthRatio;
                    Run.eventDepth = Run.eventStart + PavementSpeed * (dt - overshoot);
                }
                marker.gameObject.SetActive(true);
                vehicle.gameObject.SetActive(k==2 || k==6);
                rotorcraft.gameObject.SetActive(k==1);
            }
        }
        const float EventDuration=3f, EventHalfWidth=1.25f;

        // Only the visual attachments follow the displayed body. Hit tests use the
        // swept root path after ZSRHero.Update, just like gate and spit contacts.
        void CompleteFieldFrame(float dt)
        {
            if(blackout)lamp.transform.position=Hero.VisualFeet+new Vector3(0,1.48f,.5f);
            if(Run.robot>0)bot.position=RobotPosition();
            breach?.Advance(PavementSpeed * dt);
            if(Run.eventKind<0)return;
            int kind = Run.eventKind;
            float sample, t, z;
            if (kind <= 2)
            {
                sample = Run.MoveEvent(dt, PavementSpeed);
                z = Mathf.Max(0f, Run.eventDepth);
                t = Mathf.Clamp01(z / Mathf.Max(.001f, Run.eventStart));
                if (kind == 0)
                {
                    float opening = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(19f, 6f, z));
                    if (breach != null && breach.Show(road, Run.eventX, Run.eventDepth, opening))
                    {
                        combatEffects.Crumble(new Vector3(Run.eventX, 0f, z));
                        audioSource.PlayOneShot(boomAudio, .32f);
                    }
                }
            }
            else
            {
                // Scripted rescue and supply windows have a fixed clock.
                float remaining = Run.eventTime;
                Run.eventTime = Mathf.Max(0, remaining - dt);
                sample = Run.eventTime > .00001f ? -1f : dt > 0 ? Mathf.Clamp01(remaining / dt) : 1f;
                t = Run.eventTime / EventDuration;
                z = t * 24f;
            }
            marker.position = new Vector3(Run.eventX, 0f, z);
            if(sample >= 0f)
            {
                float impactX=Mathf.Lerp(Hero.PreviousX,Hero.PositionX,sample);
                Run.eventTime=0;
                Run.eventKind=-1;
                HideEvent();
                if(Hero.Health>0)ResolveEvent(kind,impactX);
                return;
            }
            combatEffects.ShowRoute(marker.position,EventHalfWidth,1-t,kind);
            if(kind is 2 or 6)
                vehicle.position=marker.position+Vector3.forward*(kind==6 ? 3f : 0f);
            if(kind==1)
            {
                // Accelerating descent, failing rotor and a bank toward the
                // marked lane. The cockpit reaches the blast centre on impact.
                float fall=1f-t;
                float side=Run.eventX<0f ? -1f : 1f;
                rotorcraft.position=marker.position+new Vector3(-side*5f*t,8f*(1f-fall*fall)+.76f,1.5f*t);
                rotorcraft.localRotation=Quaternion.Euler(7f+17f*fall,side*(36f-54f*fall),-side*(8f+51f*fall*fall));
                rotor.Rotate(0,(840f-475f*fall)*dt,0);
            }
        }

        void HideEvent()
        {
            combatEffects.HideRoute();
            marker.gameObject.SetActive(false);
            vehicle.gameObject.SetActive(false);
            rotorcraft.gameObject.SetActive(false);
        }

        void ResolveEvent(int kind,float impactX)
        {
            float distance=Mathf.Abs(impactX-Run.eventX);
            bool inside=distance<=EventHalfWidth;
            if(kind<=2)
            {
                if(kind!=0)Blast(marker.position,2.4f,110);
                if(inside)HurtPlayer(16,kind==0 ? ZSRDamageKind.Collapse : ZSRDamageKind.Explosion,Run.eventX);
                else if(distance<1.9f)NearMiss(Run.eventX);
            }
            else if(kind==9 && inside)
            {
                Run.gap=Mathf.Min(5,Run.gap);
                CallPack(2,ZombieType.Runner);
                Earned+=300;Notify("РИСК  +300",1);
            }
            else if(kind==5 && inside)
            {
                Run.rescued++;
                Earned+=100;
                bool boat=Run.Campaign && Run.events==1 && Run.finalRoute==1;
                Notify(boat ? "ЛОДКА У ПРИЧАЛА  +100" : "СПАСЕНО  "+Run.rescued,1);
            }
            else if(kind==6 && inside && Pace==ZSRPace.Surge)
            {
                if (Run.Limited)
                {
                    Run.supplies++;
                    int ammo = Mathf.Min(Magazine - Ammo, (Magazine + 1) / 2);
                    Ammo += ammo;
                    Earned += 150;
                    Notify("ГРУЗ  +" + ammo + " ПАТР.  •  +150", 1.5f);
                    return;
                }
                if(Equipped(0))Medkits++;
                else HealHero(35,false);
                Earned+=150;
                bool clinic=Run.Campaign && Run.events==1 && Run.finalRoute==2;
                Notify(clinic ? "ВАКЦИНА НА БОРТУ  +150" : "МАШИНА  +150  •  ПОМОЩЬ",1);
            }
        }
        bool ModeClear()=>Run.route switch
        {
            Route.Rescue => Run.rescued >= Run.RescueTarget, Route.Hunt => Run.bosses >= 3,
            Route.Daily => Run.DailyKind switch { 0 => Eliminated >= Run.DailyTarget, 1 => true, _ => Run.best >= Run.DailyTarget },
            _ => true
        };
        float WaveScale() => Run.WaveFactor(Elapsed, LevelLength);
    }
}
