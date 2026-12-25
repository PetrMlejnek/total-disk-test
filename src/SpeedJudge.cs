using System;
using System.Collections.Generic;

namespace TotalDiskTest
{
    /// <summary>Jak si test vede proti tomu, co disk umí.</summary>
    internal enum SpeedLevel
    {
        Unknown,    // není s čím srovnat a nic známého test nebrzdí
        Ok,         // zápis odpovídá rychlosti čtení téhož disku
        Slow        // test běží znatelně pomaleji, než disk umí
    }

    /// <summary>Co test brzdí.</summary>
    [Flags]
    internal enum SlowCause
    {
        None = 0,
        Usb = 1,            // pomalý port USB
        Neighbour = 2,      // ve stejném rámečku právě pracuje další disk
        CacheOff = 4,       // disk má vypnutou vyrovnávací paměť zápisu
        Ratio = 8,          // zápis je výrazně pomalejší než čtení na stejném místě
        CacheUnknown = 16   // stav vyrovnávací paměti zápisu se nepodařilo zjistit
    }

    /// <summary>Posouzení rychlosti v jednom okamžiku testu: barva a věta, která ji vysvětluje.</summary>
    internal sealed class SpeedVerdict
    {
        public SpeedLevel Level;
        public SlowCause Causes;
        public string Text;             // řádek pod stavem testu; null = není co říct
        public double Ratio = -1;       // rychlost zápisu proti čtení na stejném místě (1 = stejná); -1 = neporovnáno
    }

    /// <summary>
    /// Posuzuje, jestli test běží tak rychle, jak disk umí. Nevychází z tabulky „správných“ rychlostí podle typu disku:
    /// disky se stejnými otáčkami zvládají od desítek po stovky MB/s a odhad by hlásil plané poplachy. Srovnává jen to,
    /// co program opravdu ví: zápis pevného disku s rychlostí, jakou tentýž disk na stejném místě čte, a známé brzdy
    /// (pomalé USB, vypnutá vyrovnávací paměť zápisu, druhý disk pracující ve stejném rámečku).
    /// </summary>
    internal static class SpeedJudge
    {
        /// <summary>Zápis pod tímto podílem rychlosti čtení na stejném místě se bere jako pomalý.</summary>
        public const double SlowRatio = 0.5;
        /// <summary>Od tohoto podílu se zápis popisuje jako stejně rychlý jako čtení.</summary>
        public const double SameRatio = 0.95;
        /// <summary>
        /// Pomalý port USB se bere jako brzda, když test běží aspoň na tomto podílu toho, co port přenese.
        /// Disk, který je výrazně pomalejší než port (starý disk IDE), port nebrzdí.
        /// </summary>
        public const double UsbNearLimit = 0.6;

        /// <summary>Podíl v procentech pro zobrazení (nejméně 1).</summary>
        public static int Pct(double ratio)
        {
            return (int)Math.Max(1, Math.Round(100 * ratio));
        }

        /// <summary>
        /// Rychlost čtení (MB/s) v daném místě disku (0–1), lineárně mezi změřenými místy; před prvním a za posledním
        /// platí jejich hodnota. Vrací -1, když není z čeho vycházet.
        /// </summary>
        public static double RefAt(double[] pos, double[] mbps, double fraction)
        {
            if (pos == null || mbps == null || pos.Length == 0 || pos.Length != mbps.Length) return -1;
            if (fraction <= pos[0]) return mbps[0];
            for (int i = 1; i < pos.Length; i++)
            {
                if (fraction > pos[i]) continue;
                double span = pos[i] - pos[i - 1];
                if (span <= 0) return mbps[i];
                return mbps[i - 1] + (mbps[i] - mbps[i - 1]) * (fraction - pos[i - 1]) / span;
            }
            return mbps[mbps.Length - 1];
        }

        /// <summary>Možné příčiny pomalého zápisu, když žádnou program nezná jistě.</summary>
        public static string PossibleCauses(bool cacheUnknown)
        {
            return L.T("možné příčiny: ", "possible causes: ") +
                   (cacheUnknown ? L.T("vypnutá vyrovnávací paměť zápisu, ", "a write cache that is turned off, ") : "") +
                   L.T("šindelový zápis (SMR) nebo jiný program pracující s diskem", "shingled recording (SMR) or another program working with the disk");
        }

        /// <summary>Věta o pomalém portu USB: kolik zhruba přenese (odhad, skutečný můstek může být o něco rychlejší).</summary>
        static string UsbLimit(UsbLink usb)
        {
            return usb.Name + (usb.PracticalSpeed > 0 ? L.T(" přenese jen kolem ", " carries only around ") + Fmt.Speed(usb.PracticalSpeed)
                                                      : L.T(" je pomalé", " is slow"));
        }

        /// <param name="kind">Druh běžícího testu.</param>
        /// <param name="hdd">Plotnový disk; u SSD se zápis se čtením nesrovnává, tam je pomalejší zápis běžný.</param>
        /// <param name="speedMbps">Rychlost testu v posledních blocích mapy (MB/s); záporná = zatím neznámá.</param>
        /// <param name="refMbps">Rychlost čtení na stejném místě změřená před testem zápisu (MB/s); záporná = neměřeno.</param>
        /// <param name="usb">Připojení přes USB, nebo null.</param>
        /// <param name="writeCache">Vyrovnávací paměť zápisu v disku: zapnutá, vypnutá, nebo neznámo.</param>
        /// <param name="neighbour">Disk ve stejném rámečku, který právě pracuje; null = žádný.</param>
        public static SpeedVerdict Judge(TestKind kind, bool hdd, double speedMbps, double refMbps, UsbLink usb, bool? writeCache, string neighbour)
        {
            SpeedVerdict v = new SpeedVerdict();
            List<string> why = new List<string>();
            bool write = kind == TestKind.Write;
            if (write && hdd && speedMbps > 0 && refMbps > 0) v.Ratio = speedMbps / refMbps;

            // Pomalý port brzdí jen disk, který by uměl víc: pozná se to tak, že test běží těsně pod tím, co port přenese.
            if (usb != null && usb.IsSlow && speedMbps > 0 && (usb.PracticalSpeed <= 0 || speedMbps * 1e6 >= UsbNearLimit * usb.PracticalSpeed))
            {
                v.Causes |= SlowCause.Usb;
                why.Add(L.T("připojení přes ", "the connection through ") + UsbLimit(usb));
            }
            if (!string.IsNullOrEmpty(neighbour))
            {
                v.Causes |= SlowCause.Neighbour;
                why.Add(L.T("ve stejném rámečku právě pracuje i ", "in the same enclosure ") + neighbour +
                        L.T(" a oba disky se dělí o jeden čip", " is working at the same time and both disks share one chip"));
            }
            if (v.Ratio >= 0 && v.Ratio < SlowRatio)
            {
                v.Causes |= SlowCause.Ratio;
                why.Add(L.T("zápis běží na ", "writing runs at ") + Pct(v.Ratio) + L.T(" % rychlosti čtení v tomto místě", " % of the read speed in this place"));
                if (writeCache == false)
                {
                    v.Causes |= SlowCause.CacheOff;
                    why.Add(L.T("disk má vypnutou vyrovnávací paměť zápisu", "the disk has its write cache turned off"));
                }
                else if ((v.Causes & (SlowCause.Usb | SlowCause.Neighbour)) == 0)
                {
                    if (writeCache == null) v.Causes |= SlowCause.CacheUnknown;
                    why.Add(PossibleCauses(writeCache == null));
                }
            }
            else if (write && writeCache == false && v.Ratio < 0 && refMbps <= 0)
            {
                // Není s čím srovnat, ale vypnutá paměť zápis brzdí vždy.
                v.Causes |= SlowCause.CacheOff;
                why.Add(L.T("disk má vypnutou vyrovnávací paměť zápisu", "the disk has its write cache turned off"));
            }

            if (v.Causes == SlowCause.Usb)
            {
                // U portu jde o úsudek, ne o měření, proto opatrnější formulace.
                v.Level = SpeedLevel.Slow;
                v.Text = L.T("Rychlost nejspíš omezuje připojení: ", "The speed is most likely limited by the connection: ") + UsbLimit(usb) + ".";
            }
            else if (why.Count > 0)
            {
                v.Level = SpeedLevel.Slow;
                v.Text = L.T("Pomalejší, než disk umí: ", "Slower than the disk can go: ") + string.Join("; ", why.ToArray()) + ".";
            }
            else if (v.Ratio >= 0)
            {
                v.Level = SpeedLevel.Ok;
                v.Text = v.Ratio >= SameRatio
                    ? L.T("Rychlost je v pořádku: zápis je tu stejně rychlý jako čtení.", "The speed is fine: writing is as fast as reading here.")
                    : L.T("Rychlost je v pořádku: zápis běží na ", "The speed is fine: writing runs at ") + Pct(v.Ratio) +
                      L.T(" % rychlosti čtení v tomto místě.", " % of the read speed in this place.");
            }
            return v;
        }
    }
}
