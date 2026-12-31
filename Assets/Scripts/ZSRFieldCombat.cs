using UnityEngine;
using UnityEngine.InputSystem;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRGame
    {
        internal int Stock(int i)=>Run.slots[i] switch {0=>Medkits,1=>Grenades,2=>Drones,_=>Run.charges[i]};
        internal void UseSlot(int i)
        {
            if(!IsRunning || Hero.Health<=0 || (uint)i>=3 || Stock(i)<=0)return;
            int tool=Run.slots[i];
            if (tool != 2 && Hero.IsUsingItem) return;
            if (Run.ToolRemaining(tool, droneTimer, shieldTimer) > 0f) return;
            Vector3 at=Hero.VisualFeet;
            var target=tool is 9 or 12 ? FindTarget() : null;
            switch(tool)
            {
                case 0:UseMedkit();return;
                case 1:ThrowGrenade();return;
                case 2:UseDrone();return;
                case 3:
                    Blast(at+Vector3.back,4,180);
                    Run.gap=Run.MaxGap;
                    break;
                case 4:Run.fire=6;Run.fireX=Hero.PositionX;Run.fireTick=0;break;
                case 5:
                    foreach(var z in enemies) if(z.Alive && z.DistanceZ<17) z.Chill(3);
                    combatEffects.BonusPickup(at,Color.cyan);
                    break;
                case 6:Run.haste=6;break;
                case 7:Run.turret=10;Run.turretX=Hero.PositionX;break;
                case 8:shieldTimer=Mathf.Max(shieldTimer,9);break;
                case 9:
                    if(target==null)return;
                    combatEffects.Streak(Hero.Muzzle,target.AimPoint,Color.yellow,.06f);
                    Blast(target.transform.position,4,420);
                    break;
                case 10:Run.robot=16;break;
                case 11:
                    for(int j=-1;j<=1;j++)
                    {
                        Vector3 point=new Vector3(3*j,0,9+j*4);
                        combatEffects.Streak(point+Vector3.up*9,point,Color.yellow,.055f);
                        Blast(point,4,380);
                    }
                    break;
                case 12:
                    if(target==null)return;
                    Chain(Hero.Muzzle,target,5,320);
                    break;
                default:return;
            }
            Run.charges[i]--;
            if(Hero.Health<=0)return;
            Hero.UseItem(false);
            Notify(Expedition.Tools[tool].ToUpperInvariant(),1.1f);
        }

        void Chain(Vector3 origin,ZSRZombie first,int count,int damage)
        {
            int stamp=++chainIndex;
            for(var z=first;z!=null && count>0;count--)
            {
                z.chain=stamp;
                Vector3 point=z.AimPoint;
                combatEffects.Streak(origin,point,Color.cyan,.02f);
                z.TakeHit(damage,origin);
                origin=point;
                z=null;
                float best=36;
                foreach(var next in enemies)
                {
                    if(!next.Alive || next.chain==stamp || next.DistanceZ<0)continue;
                    float d=(next.AimPoint-origin).sqrMagnitude;
                    if(d>=best || TryShotBlock(origin,next.AimPoint,out _))continue;
                    best=d;z=next;
                }
            }
        }
        int chainIndex;
        void Blast(Vector3 at,float radius,int damage)
        {
            combatEffects.Explode(at,radius,DepthRatio);
            audioSource.PlayOneShot(boomAudio,.51f);
            float depth = DepthRatio;
            foreach (var z in enemies)
            {
                if (!z.Alive) continue;
                float reach = ExplosionDistance(z.transform.position, at, depth) / radius;
                if (reach > 1f) continue;
                float falloff = reach * reach * (3f - 2f * reach);
                z.TakeBlast(Mathf.Max(1, Mathf.RoundToInt(damage * (1f - .55f * falloff))),
                    at, 1f - .85f * falloff);
            }
        }

        internal void Skill()
        {
            if(!IsRunning || Hero.Health<=0 || Run.charge<100 || Run.special>0)return;
            Run.charge=0;
            Run.special=SelectedHero==0?6:5;
            if(SelectedHero==0 && !Run.Limited) { reloading=false;Ammo=Magazine;shootTimer=0; }
            combatEffects.BonusPickup(Hero.VisualFeet,SelectedHero==0?Color.red:Color.cyan);
            Notify(SelectedHero==0?"ЯРОСТЬ":"КОНЦЕНТРАЦИЯ",1.3f);
        }
        internal void NearMiss(float obstacleX)
        {
            float dx=Hero.PositionX-Hero.PreviousX;
            if(Mathf.Abs(dx)>.001f){Run.lastDir=Mathf.Sign(dx);Run.lastCut=.15f;}
            if(!IsRunning || Hero.Health<=0 || (Hero.PositionX-obstacleX)*Run.lastDir<=0 || !Run.Dodge())return;
            Earned+=35;
            Notify("УКЛОНЕНИЕ  +35",1);
            combatEffects.BonusPickup(Hero.VisualFeet,Color.cyan);
        }
        internal bool CanSmash(int kind)=>SelectedHero==0 && kind==3 &&
            (Pace==ZSRPace.Surge || Run.special>0);

        internal void GainPower(int index, bool canStartLink = true)
        {
            if(!IsRunning || Hero.Health<=0 || (uint)index>=10)return;
            if(index==(int)Power.Infinite && Run.Limited)index=(int)Power.Ice;
            if(index==(int)Power.Triple && !Run.Active(Power.Triple))
            {
                if(Hero.Health<=15) {Notify("ДЛЯ ×3 НУЖНО БОЛЬШЕ 15 HP",1.5f);return;}
                Hero.Health-=15;
                DamageFlash=.35f;
            }
            Run.powers[index] = Expedition.PowerSeconds(index, Run.rooms[7]);
            if(index==1 && !Run.Limited && reloading){Ammo=Magazine;reloading=false;shootTimer=0;}
            bool linked = Run.LinkGate((BonusKind)(6 + index), canStartLink);
            if (linked) Earned += ExpeditionRun.LinkCoins;
            string reward = linked ? Expedition.Gates[index] : Expedition.GateTips[index].ToUpperInvariant();
            Notify(linked ? reward + "  •  +" + ExpeditionRun.LinkCoins + " МОНЕТ" : reward,1.7f);
            combatEffects.BonusPickup(Hero.VisualFeet, ZSRVeilGateView.Appearance((BonusKind)(6 + index)).tint);
            audioSource.PlayOneShot(winAudio,.35f);
        }
        internal bool Rage=>SelectedHero==0 && Run.special>0;
        internal bool FreeAmmo=>!Run.Limited && (Rage || Run.Active(Power.Infinite));
        internal float ReloadScale=>Expedition.ReloadScale(SelectedHero,Run.mods)*(Run.streak>=20?.84f:1)*(Run.haste>0?.68f:1);
        internal int ModifiedDamage(ZSRZombie z,int raw)
        {
            float crit=(SelectedHero==1?.075f:0)+Expedition.Bonus(Run.mods,0)+Expedition.Bonus(Run.mods,7);
            bool critical=Run.Active(Power.Critical) || Plan.Roll(19,++Run.shot)<crit;
            float scale=Expedition.DamageScale(Run.rooms[0],Run.mods)*(z.Kind==ZombieType.Armored?1f+Expedition.Bonus(Run.mods,5):1f);
            if(Run.linkEffect==LinkEffect.Volley) scale*=1.15f;
            if(Rage) scale*=1.35f;
            if(critical)scale*=1.7f;
            if(Run.streak>=35)scale*=1.15f;
            if(Run.Active(Power.Triple))scale*=doubleTimer>0?1.5f:3;
            return Mathf.RoundToInt(raw*scale);
        }
        internal void HitEffects(ZSRZombie target,Vector3 hit,int damage)
        {
            if(Run.Active(Power.Ice))target.Chill(.7f);
            if(Run.Active(Power.Fire))target.Ignite(damage);
            if(Run.Active(Power.Blast))
            {
                combatEffects.BlastRound(hit);
                float depth = DepthRatio;
                foreach (var z in enemies)
                    if (z != target && z.Alive && ExplosionDistance(z.AimPoint, hit, depth) < 2.24f)
                        z.TakeBlast(damage / 2, hit, .24f);
            }
            if(Run.Active(Power.Bounce))
            {
                foreach(var z in enemies)
                    if(z!=target && z.Alive && z.DistanceZ>0 && (z.AimPoint-hit).sqrMagnitude<25 &&
                        !TryShotBlock(hit,z.AimPoint,out _))
                    {
                        combatEffects.Streak(hit,z.AimPoint,Color.yellow,.012f);
                        z.TakeHit(damage/2,hit);
                        break;
                    }
            }
        }

        void UpdateField(float dt)
        {
            Run.distance+=dt*PavementSpeed;
            if (Run.route == Route.Endless && Run.distance >= (Run.milestones + 1) * 1000)
            {
                Run.milestones++;
                int bonus = 80 + Mathf.Min(12, Run.milestones) * 20;
                Earned += bonus;
                Run.Gain(25);
                if (Run.milestones % 2 == 0) HealHero(15, false);
                else Run.night = Mathf.Max(Run.night, 12);
                Notify(Run.milestones + " КМ  •  +" + bonus + (Run.milestones % 2 == 0 ? "  •  ПОМОЩЬ" : "  •  ТЕМНОТА"), 2);
            }
            if (Run.route == Route.Survival && Run.phase < 2 && Run.PhaseTime(Elapsed, LevelLength) >= Run.phase + 1)
            {
                Run.phase++;
                Run.gap = Mathf.Min(Run.MaxGap, Run.gap + 5);
                Run.Gain(20);
                Notify("ВОЛНА " + (Run.phase + 1) + " / 3  •  +20 ЗАРЯДА", 2);
            }
            var keys=Keyboard.current;
            if(keys!=null)
            {
                if(keys.qKey.wasPressedThisFrame) Skill();
                if(keys.digit1Key.wasPressedThisFrame)UseSlot(0);
                if(keys.digit2Key.wasPressedThisFrame)UseSlot(1);
                if(keys.digit3Key.wasPressedThisFrame)UseSlot(2);
            }
            if(Run.gap<=0 && Run.alarm<=0)
            {
                HurtPlayer(12,ZSRDamageKind.Bite,Hero.PositionX);
                Run.gap=6;Run.alarm=1.5f;
            }
            if(Hero.Health<=0)return;
            if(Run.fire>0)
            {
                Run.fire-=dt;
                Run.fireTick-=dt;
                if(Run.fireTick<=0)
                {
                    Run.fireTick+=.32f;
                    for(int i=1;i<=4;i++)combatEffects.Hit(new Vector3(Run.fireX,.15f,i*2.7f),true);
                    foreach(var z in enemies) if(z.Alive && Mathf.Abs(z.X-Run.fireX)<1.6f && z.DistanceZ<13 && z.DistanceZ>0)
                        z.Ignite(110);
                }
            }
            Run.turret=Mathf.Max(0,Run.turret-dt);
            Run.robot=Mathf.Max(0,Run.robot-dt);
            if((Run.turret>0 || Run.robot>0) && (Run.supportFire-=dt)<=0)
            {
                Run.supportFire+=.32f;
                if(Run.turret>0) SupportShot(Run.turretX,false);
                if(Run.robot>0) SupportShot(RobotPosition().x,true);
            }
            FieldEvents(dt);
        }
        Vector3 RobotPosition()=>new Vector3(Mathf.Clamp(Hero.VisualFeet.x-1,-4.55f,4.55f),
            1.5f+.09f*Mathf.Sin(Elapsed*4),.25f);

        void SupportShot(float x,bool robot)
        {
            var z=robot?FindTarget(x,1):null;
            if(!robot)
            {
                foreach(var candidate in enemies)
                {
                    if(!candidate.Alive || candidate.DistanceZ<1 || Mathf.Abs(candidate.X-x)>2) continue;
                    if(z==null || candidate.DistanceZ<z.DistanceZ)z=candidate;
                }
            }
            if(z==null)return;
            Vector3 from=robot?RobotPosition():new Vector3(x,.85f,.25f);
            bool blocked=TryShotBlock(from,z.AimPoint,out var end);
            combatEffects.Streak(from,end,robot?Color.cyan:Color.yellow,.018f);
            if(!blocked)z.TakeHit(robot?105:65,from);
        }
        internal void RewardKill(ZSRZombie z)
        {
            if(Hero.Health<=0)return;
            Run.streak++;
            bool personalBest = Run.streak > Run.best;
            Run.best=Mathf.Max(Run.streak,Run.best);
            Run.Gain(6);
            if(Run.Active(Power.Drain))Hero.Health=Mathf.Min(Hero.MaxHealth,Hero.Health+3);
            int n=Run.streak;
            if(n==50){doubleTimer=Mathf.Max(7,doubleTimer);rapidTimer=Mathf.Max(7,rapidTimer);}
            if(n==100 && personalBest)Earned+=1000;
            if(n is 5 or 10 or 20 or 35 or 50 or 100)Notify("СЕРИЯ  "+n,1);
            if (z.Kind == ZombieType.Boss)
            {
                Run.bosses++;
                if (Run.route == Route.Hunt && Run.bosses < 3)
                {
                    Run.nextEvent = Mathf.Max(Elapsed + 3.25f, Run.BossArrival);
                    Notify("БОСС ПОВЕРЖЕН  •  " + Run.bosses + " / 3", 1.6f);
                }
            }
            int value=z.Kind switch {ZombieType.Boss=>1200,ZombieType.Brute=>115,ZombieType.Armored=>44,_=>20};
            Earned+=Expedition.Reward(n,value,Run.Active(Power.Gold));
            if(z.strain==Strain.Exploder)z.DetonateStrain();
            if(z.strain==Strain.Nest)CallPack(z.X,ZombieType.Crawler);
        }
    }
}
