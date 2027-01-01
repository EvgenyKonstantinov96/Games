using UnityEngine;

namespace ZombieSurvivalRun
{
    // One dry voice channel. A new line always replaces its predecessor.
    [DefaultExecutionOrder(55)]
    internal sealed class ZSRRadio : MonoBehaviour
    {
        readonly AudioClip[,] clips=new AudioClip[2,Expedition.RadioCount+1];
        AudioSource channel;
        internal bool Speaking => channel != null && channel.isPlaying;
        ZSRGame game;
        ExpeditionRun run;
        bool muted,paused;
        int previousLine=-1,previousEvent;

        void Awake()
        {
            game=GetComponent<ZSRGame>();
            channel=gameObject.AddComponent<AudioSource>();
            channel.playOnAwake=false;
            channel.spatialBlend=0;
            channel.priority=40;
            channel.volume=.69f;
        }

        void LateUpdate()
        {
            if(game==null)return;
            if(run!=game.Run)
            {
                StopLine();
                run=game.Run;
                previousEvent=0;
                muted=game.Read("muteVoice")==1;
                if(!muted)
                {
                    if(game.Level==1 && run.Campaign){Load(0,Expedition.RadioCount);Load(1,Expedition.RadioCount);}
                    if(run.route!=Route.Hunt)
                        for(int i=0;i<Expedition.RadioCount;i++) Load(1-game.SelectedHero,i);
                }
            }
            if(muted)return;
            if(game.State==ZSRState.Briefing && game.Level==1)
            {
                if(previousLine!=game.DialogueIndex)
                {
                    previousLine=game.DialogueIndex;
                    Play(previousLine,Expedition.RadioCount);
                }
                return;
            }
            if(game.State==ZSRState.Paused)
            {
                if(!paused){channel.Pause();paused=true;}
                return;
            }
            if(!game.IsRunning)
            {
                if(previousLine>=0 || paused || channel.clip!=null)StopLine();
                return;
            }
            if(previousLine>=0)StopLine();
            if(paused){channel.UnPause();paused=false;}
            if(previousEvent==run.events)return;
            previousEvent=run.events;
            if(run.radioTime>0 && (uint)run.radio<Expedition.RadioCount)Play(1-game.SelectedHero,run.radio);
        }

        void StopLine()
        {
            previousLine=-1;
            channel.Stop();
            channel.clip=null;
            paused=false;
        }

        void Load(int speaker,int line)
        {
            if(clips[speaker,line]!=null)return;
            string asset="Audio/Radio"+(speaker==0?"Max":"Eva")+line;
            clips[speaker,line]=Resources.Load<AudioClip>(asset);
            if(clips[speaker,line]==null)Debug.LogWarning("Missing radio line "+asset);
        }

        void Play(int speaker,int line)
        {
            channel.Stop();
            channel.clip=clips[speaker,line];
            if(channel.clip!=null)channel.Play();
        }
    }
}
