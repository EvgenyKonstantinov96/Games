using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace ZombieSurvivalRun
{
    // No connection, location permission or dependency on campaign saves.
    internal static class ZSRLocale
    {
        const string Preference = "zsr_language_v1";
        internal static readonly string[] Codes = { "ru", "en", "es", "pt", "fr", "de" };
        internal static readonly string[] Names = { "Русский", "English", "Español", "Português", "Français", "Deutsch" };
        internal static string Code { get; private set; } = "ru";
        internal static bool Automatic { get; private set; } = true;
        internal static string Name => Names[Array.IndexOf(Codes, Code)];
        internal static string AutoName => Names[Array.IndexOf(Codes, DeviceCode())];
        internal static string GateAtlas => Code == "ru" ? "ProductionArt/TrackGateLabels" : "Languages/Gates_" + Code;

        // Prefer a country hint in single-language markets. In multilingual
        // markets respect the system language instead of guessing by geography.
        internal static string Resolve(string preference, string language, string region)
        {
            if (Array.IndexOf(Codes, preference) >= 0) return preference;
            string tag = (language ?? "").Replace('_','-').ToLowerInvariant();
            int split = tag.IndexOf('-');
            if (split >= 0)
            {
                if (string.IsNullOrEmpty(region)) region = tag.Substring(tag.LastIndexOf('-')+1);
                tag = tag.Substring(0,split);
            }
            return region?.ToUpperInvariant() switch
            {
                "RU" => "ru",
                "US" or "GB" or "AU" or "NZ" or "IE" => "en",
                "ES" or "MX" or "AR" or "CO" or "PE" or "CL" or "VE" or "BO" or "EC" or "UY" or
                "PY" or "PA" or "CR" or "DO" or "GT" or "CU" or "NI" or "HN" or "SV" or "PR" => "es",
                "BR" or "PT" or "AO" or "MZ" or "CV" => "pt",
                "FR" or "MC" or "SN" or "CI" => "fr",
                "DE" or "AT" or "LI" => "de",
                _ => Array.IndexOf(Codes,tag)>=0 ? tag : "en"
            };
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // Country of the currently registered carrier, including when roaming.
        // No phone identifiers, SIM data, network requests or GPS permission.
        static string CarrierRegion()
        {
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var phone = activity?.Call<AndroidJavaObject>("getSystemService", "phone");
                return phone?.Call<string>("getNetworkCountryIso");
            }
            catch (AndroidJavaException) { return null; } // Wi-Fi only or no telephony service.
        }
#endif

        static string DeviceCode()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Android's managed culture can be invariant under IL2CPP.
            try
            {
                using var javaLocale = new AndroidJavaClass("java.util.Locale");
                using var current = javaLocale.CallStatic<AndroidJavaObject>("getDefault");
                string language = current.Call<string>("getLanguage");
                string region = CarrierRegion();
                if (string.IsNullOrWhiteSpace(region)) region = current.Call<string>("getCountry");
                if (!string.IsNullOrEmpty(language) || !string.IsNullOrEmpty(region))
                    return Resolve("",language,region);
            }
            catch (AndroidJavaException) { /* use Unity's system language below */ }
#endif
            var culture = CultureInfo.CurrentCulture;
            string regionCode = "";
            if (!culture.IsNeutralCulture && culture.Name.Length > 0)
            {
                try { regionCode = new RegionInfo(culture.Name).TwoLetterISORegionName; }
                catch (ArgumentException) { }
            }
            string system = Application.systemLanguage switch
            {
                SystemLanguage.Russian => "ru", SystemLanguage.Spanish => "es",
                SystemLanguage.French => "fr", SystemLanguage.German => "de",
                SystemLanguage.Portuguese => "pt", SystemLanguage.English => "en",
                _ => culture.TwoLetterISOLanguageName
            };
            return Resolve("",system,regionCode);
        }

        internal static bool Refresh()
        {
            string saved = PlayerPrefs.GetString(Preference,"");
            Automatic = Array.IndexOf(Codes,saved)<0;
            string requested = Automatic ? DeviceCode() : saved;
            if (Code == requested) return false;
            if (!Load(requested) && (requested=="en" || !Load("en"))) Load("ru");
            return true;
        }

        internal static void Select(string code)
        {
            if (code != "" && Array.IndexOf(Codes,code)<0) return;
            PlayerPrefs.SetString(Preference,code);
            PlayerPrefs.Save();
            Refresh();
        }

        static Dictionary<string,string> lines;
        static Dictionary<char,List<string>> fragments;

        static bool Load(string code)
        {
            if (code=="ru")
            {
                Code=code;
                lines=null;
                fragments=null;
                return true;
            }
            var asset=Resources.Load<TextAsset>("Languages/"+code);
            if (asset==null) return false;
            var table=new Dictionary<string,string>(3000,StringComparer.Ordinal);
            var starts=new Dictionary<char,List<string>>();
            foreach(string row in asset.text.Split('\n'))
            {
                if (row.Length==0 || row=="\r") continue;
                string[] fields=row.TrimEnd('\r').Split('\t');
                if (fields.Length!=3 || fields[1].Length==0 || fields[2].Length==0) return false;
                string key=fields[1].Replace("\\n","\n");
                string text=fields[2].Replace("\\n","\n");
                table[key]=text;
                if (fields[0]!="ui") continue;
                if (!starts.TryGetValue(key[0],out var options)) starts[key[0]]=options=new List<string>();
                options.Add(key);
            }
            if (!table.ContainsKey("Язык") || !table.ContainsKey("ИГРАТЬ")) return false;
            foreach(var options in starts.Values) options.Sort((a,b)=>b.Length.CompareTo(a.Length));
            fragments=starts;
            lines=table;
            Code=code;
            return true;
        }

        // Story and static UI strings are exact matches. Composed notices can
        // contain numbers, equipment names, timers and symbols in between labels.
        // Match whole words once, never process translated output a second time.
        internal static string Text(string source)
        {
            if (lines==null || string.IsNullOrEmpty(source)) return source;
            if (lines.TryGetValue(source,out var exact)) return exact;
            StringBuilder output=null;
            int start=0;
            for (int i=0;i<source.Length;i++)
            {
                if (!fragments.TryGetValue(source[i],out var options)) continue;
                if (i>0 && char.IsLetter(source[i]) && char.IsLetter(source[i-1])) continue;
                foreach(string key in options)
                {
                    int end=i+key.Length;
                    if (end>source.Length || (end<source.Length && char.IsLetter(key[key.Length-1]) &&
                        char.IsLetter(source[end])) || string.CompareOrdinal(source,i,key,0,key.Length)!=0) continue;
                    output ??= new StringBuilder(source.Length+12);
                    output.Append(source,start,i-start).Append(lines[key]);
                    start=end;
                    i=end-1;
                    break;
                }
            }
            return output==null ? source : output.Append(source,start,source.Length-start).ToString();
        }
    }
}
