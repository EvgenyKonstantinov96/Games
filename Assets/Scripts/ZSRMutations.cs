using UnityEngine;

namespace ZombieSurvivalRun
{
    public sealed partial class ZSRZombie
    {
        internal Strain strain;
        internal int chain;
        float frozen, burn, burnTick, rush, rushLane;
        int fireDamage;
        bool alerted, exploded;
        Transform insignia;
        TextMesh mutationLabel;
        Transform growth;
        readonly Renderer[] nodules=new Renderer[3];
        internal bool Frozen=>frozen>0;
        static readonly Color[] Tints={
            Color.white,new(1,.63f,.26f),new(.40f,.87f,1),new(1,.36f,.15f),new(1,.83f,.43f),
            new(.71f,1,.26f),new(.48f,.78f,1),new(.79f,.59f,1),new(.38f,1,.70f),new(1,.46f,.19f),new(.99f,.57f,.91f)
        };
        // Reuse a single group per pooled rig. The relief provides anatomical axes and FBX scale.
        void DisplayStrain(Strain next)
        {
            if(growth!=null)growth.gameObject.SetActive(next!=Strain.Normal);
            if(next==Strain.Normal || production==null || production.ReliefAnchor==null)return;
            if(growth==null)
            {
                growth=ZSRVisuals.Pivot("Parasite cluster",production.ReliefAnchor,Vector3.zero);
                for(int i=0;i<nodules.Length;i++)
                    nodules[i]=ZSRVisuals.Sphere("Nodule",growth,Vector3.zero,Vector3.one,ZSRVisuals.Blood).GetComponent<Renderer>();
            }
            int id=(int)next;
            bool warning=next is Strain.Exploder or Strain.Ram or Strain.Siren;
            var tissue=warning?ZSRVisuals.Blood:id%2==0?ZSRVisuals.ZombieDark:ZSRVisuals.Olive;
            float spread=next is Strain.Guard or Strain.Ram ? .20f:.145f;
            for(int i=0;i<3;i++)
            {
                var n=nodules[i];
                float side=i==0?0:(i==1?-1:1);
                n.transform.localPosition=new Vector3(side*spread,.09f+Mathf.Abs(side)*.07f,i==0?.155f:.09f);
                n.transform.localScale=new Vector3(.085f,i==0?.077f:.12f,.09f)*(next is Strain.Nest or Strain.Exploder?1.45f:1f);
                n.sharedMaterial=i!=0?tissue:warning?ZSRVisuals.RedGlow:id%2==0?ZSRVisuals.BlueGlow:ZSRVisuals.GoldGlow;
            }
        }

        internal void Mutate(Strain next)
        {
            DisplayStrain(next);
            strain=next;
            frozen=burn=burnTick=rush=0;
            exploded=alerted=false;
            if(insignia!=null)insignia.gameObject.SetActive(next!=Strain.Normal);
            if(next==Strain.Normal)return;
            if(insignia==null)
            {
                insignia=ZSRVisuals.Pivot("Mutation",transform,new Vector3(0,2.1f,0));
                insignia.localRotation=Quaternion.Euler(0,180,0);
                mutationLabel=ZSRVisuals.WorldText("",insignia,Vector3.zero,.26f,Color.white);
                mutationLabel.fontStyle=FontStyle.Bold;
            }
            insignia.localPosition=Vector3.up*(Kind==ZombieType.Brute?2.95f:2.12f);
            mutationLabel.text=Expedition.Strains[(int)next].ToUpperInvariant();
            mutationLabel.color=Tints[(int)next];
            ZSRGame.Instance.Run.seen[(int)next]=true;
        }

        internal void Chill(float time)
        {
            frozen=Mathf.Max(frozen,Kind==ZombieType.Boss?time*.25f:time);
        }
        internal void Ignite(int damage)
        {
            fireDamage=Mathf.Max(1,damage/5);
            burn=1.6f;
        }
        internal void DetonateStrain()
        {
            if(exploded)return;
            exploded=true;
            var g=ZSRGame.Instance;
            g.MutantBlast(transform.position);
        }
        internal float Pursuit(ZSRGame g,float dt,ref float heroX)
        {
            frozen=Mathf.Max(0,frozen-dt);
            if(burn>0)
            {
                burn-=dt;
                burnTick-=dt;
                if(burnTick<=0){burnTick=.39f;TakeHit(fireDamage,AimPoint+Vector3.back);}
            }
            if(!Alive)return 0;
            if(strain==Strain.Mender)hitPoints=Mathf.Min(maxHitPoints,hitPoints+maxHitPoints*.06f*dt);
            if(frozen>0) return 0;
            if(!alerted && courseZ<(g.RunSpeed+walkSpeed)*1.4f+3)
            {
                alerted=true;
                rushLane=heroX;
                if(strain==Strain.Siren){g.CallPack(X,ZombieType.Runner);g.NotifyThreat("КРИКУН • ПОДКРЕПЛЕНИЕ",1);}
                if(strain is Strain.Ram or Strain.Leaper)
                {
                    rush=1.2f;
                    g.NotifyThreat(strain==Strain.Ram?"ТАРАН • УЙДИ С ЛИНИИ":"ПРЫЖОК • СМЕНИ ПОЛОСУ",1);
                }
            }
            if(strain==Strain.Hunter)heroX+=Mathf.Clamp((heroX-g.Hero.PreviousX)/dt,-7,7)*.18f;
            if(strain==Strain.Exploder && courseZ<1.6f && !exploded && !contacted)
            {
                contacted=true;
                DetonateStrain();
                Fall();
                return 0;
            }
            if(rush>0)
            {
                rush=Mathf.Max(0,rush-dt);
                heroX=rushLane;
                if (rush < .8f)
                {
                    float drive = Mathf.Min((.8f - rush) / .16f, rush / .14f);
                    return Mathf.SmoothStep(1f, 2.3f, drive);
                }
            }
            return strain==Strain.Shade && g.Run.Dark ? 1.8f:1;
        }
        internal float Jump=>strain==Strain.Leaper && rush>0 && rush<.8f ? .8f*Mathf.Sin(Mathf.PI*rush/.8f):0;
        internal void AfterContact(ZSRGame g)
        {
            if(strain==Strain.Parasite && !g.IsShielded)g.Run.parasite=1.6f;
        }
    }

    public sealed partial class ZSRGame
    {
        // Defer pack creation. Kills can occur inside pellet and explosion enumerations.
        readonly System.Collections.Generic.Queue<(float x,ZombieType kind)> packs=new();
        internal void CallPack(float x,ZombieType kind)
        {
            if(packs.Count<4)packs.Enqueue((x,kind));
        }
        internal void MutantBlast(Vector3 point)
        {
            combatEffects.Explode(point,2.4f,1);
            audioSource.PlayOneShot(boomAudio,.42f);
            if((point-new Vector3(Hero.PositionX,0f,0f)).sqrMagnitude<5.76f) HurtPlayer(16,ZSRDamageKind.Explosion,point.x);
        }
        internal int Protect(ZSRZombie actor,int damage)
        {
            if(actor.strain==Strain.Guard || actor.Kind==ZombieType.Boss)return damage;
            foreach(var z in enemies)
                if(z.strain==Strain.Guard && z.Alive && (z.transform.position-actor.transform.position).sqrMagnitude<8)
                    return Mathf.Max(1,damage*2/3);
            return damage;
        }
        static ZombieType VariantBody(Strain strain)=>strain switch
            {
                Strain.Ram=>ZombieType.Brute, Strain.Guard=>ZombieType.Armored,
                Strain.Exploder or Strain.Mender=>ZombieType.Walker,
                _=>ZombieType.Runner
            };
        internal void SpawnVariant(Strain strain,float x,float depth)
        {
            int before=enemies.Count;
            SpawnEnemy(VariantBody(strain),x,depth);
            if(enemies.Count>before)enemies[before].Mutate(strain);
        }
    }
}
