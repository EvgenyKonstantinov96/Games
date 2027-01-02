using System;
using UnityEngine;

// Clip identity observers test the real selector, not the native mixer.
namespace UnityEngine { sealed class AudioClip {} }
namespace ZombieSurvivalRun
{
    partial class Reports
    {
        readonly AudioClip[] weaponAudio = { new(), new(), new(), new() };
        readonly AudioClip[,] weaponVariations = new AudioClip[4, 2];
        readonly int[] weaponReportCursor = new int[4];
        static void Need(bool value, string message) { if (!value) throw new Exception(message); }

        internal static void Check()
        {
            var bank = new Reports();
            for (int weapon = 0; weapon < 4; weapon++)
            {
                bank.weaponVariations[weapon, 0] = new();
                bank.weaponVariations[weapon, 1] = new();
            }
            for (int shot = 0; shot < 15; shot++)
            for (int weapon = 0; weapon < 4; weapon++)
            {
                AudioClip expected = shot % 3 == 0 ? bank.weaponAudio[weapon] : bank.weaponVariations[weapon, shot % 3 - 1];
                Need(ReferenceEquals(bank.NextWeaponReport((WeaponType)weapon), expected),
                    "Each weapon must cycle its own report without another weapon changing its cursor");
            }
            for (int weapon = 0; weapon < 4; weapon++)
            {
                bank.weaponVariations[weapon, 0] = bank.weaponVariations[weapon, 1] = null;
                for (int shot = 0; shot < 6; shot++)
                    Need(ReferenceEquals(bank.NextWeaponReport((WeaponType)weapon), bank.weaponAudio[weapon]),
                        "Missing optional report must retain the working primary recording");
            }
            Console.WriteLine("REPORT SELECTOR PASS: 60 interleaved shots, independent four-weapon cursors;24 missing-variant fallbacks. Actual selector, clip observers; no native mixer assertion.");
        }
    }
}
static class WeaponAudioProbe
{
    static int Main() { try { ZombieSurvivalRun.Reports.Check(); return 0; } catch(Exception e) { Console.WriteLine(e); return 1; } }
}
