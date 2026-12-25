// Makes the screenshots used in the README: the real program window filled with MADE-UP data of a failing
// hard disk and of a worn-out SSD. The data is invented for the picture; the disks are called "Demo …" so that
// nobody takes them for a real product.
//
// No disk is read or written. The window is opened on a small temporary file and the demo data is then put
// into the window's own fields, so the picture is drawn by the same code as in the real program.
//
// Build and run: see CONTRIBUTING.md, section "README screenshots".
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace TotalDiskTest
{
    internal static class DemoShot
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const double MB = 1e6;                            // the program shows speeds in millions of bytes per second
        static MainForm form;

        // ------------------------------------------------------------------ access to the window's private parts

        static FieldInfo Field(string name)
        {
            FieldInfo fi = typeof(MainForm).GetField(name, Any);
            if (fi == null) throw new InvalidOperationException("MainForm no longer has a field named '" + name + "' – update tools/DemoShot.cs.");
            return fi;
        }

        static object Get(string name) { return Field(name).GetValue(form); }
        static void Set(string name, object value) { Field(name).SetValue(form, value); }

        static void Call(string name, params object[] args)
        {
            // Only the window's own methods: the Form class it derives from has an OnLoad of its own.
            MethodInfo mi = typeof(MainForm).GetMethod(name, Any | BindingFlags.DeclaredOnly);
            if (mi == null) throw new InvalidOperationException("MainForm no longer has a method named '" + name + "' – update tools/DemoShot.cs.");
            mi.Invoke(form, args);
        }

        static void Pump(int ms)
        {
            DateTime until = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < until) { Application.DoEvents(); Thread.Sleep(15); }
        }

        // ------------------------------------------------------------------ start

        [STAThread]
        static int Main(string[] args)
        {
            // usage: DemoShot hdd|ssd picture.png [language [tab [light|dark]]]   (language: en, cs, de…; tab: 0 = surface test, 1 = SMART, 2 = log)
            if (args.Length < 2 || (args[0] != "hdd" && args[0] != "ssd")) return 2;
            bool ssd = args[0] == "ssd";
            string png = Path.GetFullPath(args[1]);
            string image = Path.Combine(Path.GetTempPath(), "TotalDiskTest-demo-" + Guid.NewGuid().ToString("N") + ".img");
            int code = 0;
            try
            {
                File.WriteAllBytes(image, new byte[1 << 20]);
                List<string> o = new List<string>(new string[] { "--noelevate", "--lang", args.Length > 2 ? args[2] : "en", "--image", image });
                if (args.Length > 3) { o.Add("--tab"); o.Add(args[3]); }
                if (args.Length > 4) { o.Add("--theme"); o.Add(args[4]); Theme.Init(args[4]); }
                Options opt = Options.Parse(o.ToArray());
                L.Init(opt.Lang);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                form = new MainForm(opt, true, null);
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-6000, -6000);      // off the screen; the picture is drawn into a bitmap
                form.ShowInTaskbar = false;
                form.Show();
                Pump(600);
                Fill(ssd);
                Pump(2500);                                   // the progress bar needs a moment to reach its value
                Save(png);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(png + ".error.txt", ex.ToString()); } catch (Exception) { }
                code = 1;
            }
            try { File.Delete(image); } catch (Exception) { }
            Environment.Exit(code);
            return code;
        }

        static void Save(string png)
        {
            using (Bitmap whole = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(whole, new Rectangle(0, 0, form.Width, form.Height));
                // Only the inside of the window: the frame drawn into a bitmap does not look like the real one.
                Point origin = form.PointToScreen(Point.Empty);
                Rectangle inside = new Rectangle(origin.X - form.Left, origin.Y - form.Top, form.ClientSize.Width, form.ClientSize.Height);
                using (Bitmap crop = whole.Clone(inside, PixelFormat.Format24bppRgb))
                    crop.Save(png, ImageFormat.Png);
            }
        }

        // ------------------------------------------------------------------ putting the demo data into the window

        static void Fill(bool ssd)
        {
            DiskInfo d = ssd ? DemoSsd() : DemoHdd();
            TestResult r = ssd ? SsdResult(d) : HddResult(d);

            // The disk list holds only the demo disk. Nothing may start monitoring it, so SelectDisk is not called.
            ComboBox cb = (ComboBox)Get("cbDisk");
            List<DiskInfo> list = new List<DiskInfo>();
            list.Add(d);
            Set("suppressSelect", true);
            Set("disks", list);
            cb.Items.Clear();
            cb.Items.Add(d.Title);
            cb.SelectedIndex = 0;
            Set("suppressSelect", false);
            int gen = (int)Get("monGeneration") + 1;
            Set("monGeneration", gen);                        // ends the monitoring of the temporary file
            Set("current", d);
            Set("smart", null);
            Set("lastTitle", d.Signature);
            Call("UpdateInfo");

            // Temperature history: the window has been open a few minutes longer than the test took.
            double testMinutes = r.Elapsed.TotalMinutes;
            double before = ssd ? 4.3 : 3.2, after = 0.22;
            double total = before + testMinutes + after;
            List<PointF> temp = (List<PointF>)Get("tempPts");
            temp.Clear();
            int tMin = int.MaxValue, tMax = int.MinValue, tLast = 0;
            double step = ssd ? 5 / 60.0 : 0.5;
            for (double m = 0; m < total; m += step)
            {
                double warm = Math.Max(0, m - before);
                double t = ssd ? 41 + 5.4 * (1 - Math.Exp(-warm / 0.55))
                               : 33 + 11.3 * (1 - Math.Exp(-warm / 27)) + 0.45 * Math.Sin(m / 31);
                tLast = (int)Math.Round(t);
                if (tLast < tMin) tMin = tLast;
                if (tLast > tMax) tMax = tLast;
                temp.Add(new PointF((float)m, tLast));
            }
            Set("monStart", DateTime.Now.AddMinutes(-total));
            Set("tempMin", tMin);
            Set("tempMax", tMax);
            SmartData s = ssd ? SsdSmart(d, tLast) : HddSmart(d, tLast);
            // The disk's own self-test: the failing hard disk could not read a place, the SSD passed.
            SelfTestInfo self = new SelfTestInfo();
            self.Supported = true;
            self.ShortMinutes = 2;
            self.ExtendedMinutes = ssd ? 30 : 255;
            self.LastKind = ssd ? 1 : 2;
            self.Last = ssd ? SelfTestOutcome.Passed : SelfTestOutcome.Failed;
            self.LastPart = ssd ? 0 : 3;
            self.LastHours = s.PowerOnHours >= 0 ? s.PowerOnHours - (ssd ? 3 : 212) : -1;
            self.LastLba = ssd ? -1 : 1953406112L;
            s.SelfTest = self;
            Call("OnSmart", gen, s);

            // Disk load in the last minute: the test was running and ended a moment ago.
            ((List<float>)Get("loadHist")).Clear();
            Random rnd = new Random(3);
            double tail = ssd ? 505 : 101;                    // MB/s at the place where the test ended
            for (int i = 0; i < 60; i++)
            {
                bool running = i < 47;
                float pct = running ? (rnd.Next(6) == 0 ? 99f : 100f) : (i == 47 ? 31f : 0f);
                double readBps = running ? (tail + (rnd.NextDouble() - 0.5) * 6) * MB : (i == 47 ? tail * 0.3 * MB : 0);
                Call("OnLoad", gen, true, false, pct, readBps, 0.0);
            }

            // The finished test.
            Set("readResult", r);
            ((List<TestResult>)Get("runResults")).Add(r);
            ((RadioButton)Get(r.Quick ? "rbQuick" : "rbFull")).Checked = true;
            ((RadioButton)Get("rbMapRead")).Checked = true;
            BlockMapControl map = (BlockMapControl)Get("map");
            map.Result = r;
            map.ActiveCell = -1;
            map.Invalidate();
            Call("UpdateSpeedChart", r);
            ((ProgressBar)Get("progress")).Value = 1000;
            Call("ShowVerdict", r);
            Call("UpdateButtons");
        }

        // ------------------------------------------------------------------ the two demo disks

        static DiskInfo DemoHdd()
        {
            DiskInfo d = new DiskInfo();
            d.Number = 1;
            d.DevicePath = "\\\\.\\DemoDisk1";                // no such device exists
            d.Model = "Demo HDD 2TB";
            d.Serial = "DEMO-0001";
            d.Firmware = "1.00";
            d.BusType = 11;                                   // SATA
            d.Size = 2000398934016L;
            d.LogicalSector = 512;
            d.PhysicalSector = 4096;
            d.Rotational = true;
            d.RotationRate = 7200;
            AddVolume(d, "E:\\");
            return d;
        }

        static DiskInfo DemoSsd()
        {
            DiskInfo d = new DiskInfo();
            d.Number = 2;
            d.DevicePath = "\\\\.\\DemoDisk2";
            d.Model = "Demo SSD 240GB";
            d.Serial = "DEMO-0002";
            d.Firmware = "2.10";
            d.BusType = 11;
            d.Size = 240057409536L;
            d.LogicalSector = 512;
            d.PhysicalSector = 512;
            d.Rotational = false;
            d.TrimSupported = true;
            AddVolume(d, "F:\\");
            return d;
        }

        static void AddVolume(DiskInfo d, string letter)
        {
            VolumeInfo v = new VolumeInfo();
            v.MountPoints.Add(letter);
            d.Volumes.Add(v);
        }

        // ------------------------------------------------------------------ SMART

        sealed class Page
        {
            public readonly byte[] Data = new byte[512], Thresholds = new byte[512];
            int n;

            public void Add(int id, int flags, int value, int worst, int threshold, long raw)
            {
                int p = 2 + n * 12;
                Data[p] = (byte)id;
                Data[p + 1] = (byte)flags;
                Data[p + 2] = (byte)(flags >> 8);
                Data[p + 3] = (byte)value;
                Data[p + 4] = (byte)worst;
                for (int k = 0; k < 6; k++) Data[p + 5 + k] = (byte)(raw >> (8 * k));
                Thresholds[p] = (byte)id;
                Thresholds[p + 1] = (byte)threshold;
                n++;
            }
        }

        /// <summary>A hard disk that has used up its spare sectors and keeps finding new unreadable ones.</summary>
        static SmartData HddSmart(DiskInfo d, int temperature)
        {
            Page p = new Page();
            p.Add(0x01, 0x002F, 134, 100, 51, 5212);
            p.Add(0x03, 0x0027, 174, 171, 21, 4291);
            p.Add(0x04, 0x0032, 98, 98, 0, 2214);
            p.Add(0x05, 0x0033, 131, 131, 140, 1489);         // below the threshold: the disk itself reports a failure
            p.Add(0x07, 0x002E, 200, 200, 0, 0);
            p.Add(0x09, 0x0032, 44, 44, 0, 41362);
            p.Add(0x0A, 0x0032, 100, 100, 0, 0);
            p.Add(0x0C, 0x0032, 98, 98, 0, 2187);
            p.Add(0xC0, 0x0032, 200, 200, 0, 143);
            p.Add(0xC1, 0x0032, 180, 180, 0, 61240);
            p.Add(0xC2, 0x0022, 150 - temperature, 92, 0, temperature);
            p.Add(0xC4, 0x0032, 1, 1, 0, 412);
            p.Add(0xC5, 0x0032, 199, 198, 0, 312);
            p.Add(0xC6, 0x0030, 200, 199, 0, 48);
            p.Add(0xC7, 0x0032, 200, 200, 0, 0);
            p.Add(0xC8, 0x0008, 200, 198, 0, 17);
            return new SmartReader(d).ParseForTest(p.Data, p.Thresholds);
        }

        /// <summary>An SSD at the end of its rated life: 3 % left, spare blocks being used up, a few uncorrectable errors.</summary>
        static SmartData SsdSmart(DiskInfo d, int temperature)
        {
            Page p = new Page();
            p.Add(0x05, 0x0033, 62, 62, 10, 187);
            p.Add(0x09, 0x0032, 100, 100, 0, 21874);
            p.Add(0x0C, 0x0032, 100, 100, 0, 3412);
            p.Add(0xAB, 0x0032, 100, 100, 0, 23);
            p.Add(0xAC, 0x0032, 100, 100, 0, 9);
            p.Add(0xAE, 0x0030, 100, 100, 0, 141);
            p.Add(0xBB, 0x0032, 100, 100, 0, 14);
            p.Add(0xC2, 0x0022, 100 - temperature, 41, 0, temperature);
            p.Add(0xE7, 0x0013, 3, 3, 0, 97);
            p.Add(0xF1, 0x0032, 100, 100, 0, 188281250000L);  // sectors: 96.4 TB written
            p.Add(0xF2, 0x0032, 100, 100, 0, 121093750000L);
            return new SmartReader(d).ParseForTest(p.Data, p.Thresholds);
        }

        // ------------------------------------------------------------------ test results

        static double Gauss(Random rnd)
        {
            double a = 1 - rnd.NextDouble(), b = rnd.NextDouble();
            return Math.Sqrt(-2 * Math.Log(a)) * Math.Cos(2 * Math.PI * b);
        }

        /// <summary>Marks <paramref name="count"/> chunks around a place on the disk (0–1); a chunk keeps its worse state.</summary>
        static void Scatter(SortedDictionary<long, byte> spots, Random rnd, long chunks, double center, double spread, int count, byte state)
        {
            for (int i = 0; i < count; i++)
            {
                long c = (long)((center + Gauss(rnd) * spread) * chunks);
                if (c < 0 || c >= chunks) continue;
                byte old;
                if (!spots.TryGetValue(c, out old) || old < state) spots[c] = state;
            }
        }

        /// <summary>
        /// Full read test of the hard disk: a damaged area about a third of the way in, a smaller one further on
        /// and a few slow places elsewhere. Speeds follow from the time each block of the map took.
        /// </summary>
        static TestResult HddResult(DiskInfo d)
        {
            TestResult r = new TestResult(TestKind.Read, false, d.Size, 2500, d.LogicalSector, false);
            Random rnd = new Random(7);
            long chunks = d.Size / r.ChunkBytes;
            SortedDictionary<long, byte> spots = new SortedDictionary<long, byte>();
            Scatter(spots, rnd, chunks, 0.3480, 0.0050, 36, BlockState.Bad);
            Scatter(spots, rnd, chunks, 0.3480, 0.0085, 84, BlockState.Slow);
            Scatter(spots, rnd, chunks, 0.6836, 0.0012, 7, BlockState.Bad);
            Scatter(spots, rnd, chunks, 0.6836, 0.0032, 26, BlockState.Slow);
            for (int i = 0; i < 44; i++)
            {
                long c = (long)(rnd.NextDouble() * chunks);
                if (!spots.ContainsKey(c)) spots[c] = BlockState.Slow;
            }

            int[] slowIn = new int[r.CellCount], badIn = new int[r.CellCount];
            for (int i = 0; i < r.CellCount; i++) r.Cells[i] = BlockState.Ok;
            foreach (KeyValuePair<long, byte> kv in spots)
            {
                long offset = kv.Key * r.ChunkBytes;
                int c = r.CellOf(offset);
                r.AddProblem(offset, r.ChunkBytes, kv.Value);
                if (r.Cells[c] < kv.Value) r.Cells[c] = kv.Value;
                if (kv.Value == BlockState.Bad) { r.BadChunks++; badIn[c]++; } else { r.SlowChunks++; slowIn[c]++; }
            }

            double cellMB = d.Size / (double)r.CellCount / MB, seconds = 0;
            for (int i = 0; i < r.CellCount; i++)
            {
                double x = (i + 0.5) / r.CellCount;
                double speed = 204 - 104 * Math.Pow(x, 1.7) + (rnd.NextDouble() - 0.5) * 3;     // outer tracks are faster than inner ones
                double t = cellMB / speed;
                for (int k = 0; k < slowIn[i]; k++) t += 0.7 + rnd.NextDouble() * 1.8;          // a slow place answers after a pause
                for (int k = 0; k < badIn[i]; k++) t += 7 + rnd.NextDouble() * 9;               // an unreadable one after the disk gives up
                r.CellSpeed[i] = (float)(cellMB / t);
                seconds += t;
                r.TestedCells++;
                if (r.Cells[i] >= BlockState.Slow) r.ProblemCells++;
                if (r.Cells[i] == BlockState.Bad) r.BadCells++;
            }
            Finish(r, d.Size, seconds);
            r.SmartBefore = new Dictionary<int, long> { { 0x05, 1489 }, { 0xC5, 296 }, { 0xC6, 48 } };
            r.SmartAfter = new Dictionary<int, long> { { 0x05, 1489 }, { 0xC5, 312 }, { 0xC6, 48 } };
            return r;
        }

        /// <summary>
        /// Quick read test of the SSD: slow and unreadable samples scattered over the whole disk, as worn-out
        /// flash cells are. After a slow or bad place the quick test skips the rest of that sample.
        /// </summary>
        static TestResult SsdResult(DiskInfo d)
        {
            TestResult r = new TestResult(TestKind.Read, true, d.Size, 2500, d.LogicalSector, true);
            Random rnd = new Random(11);
            for (int i = 0; i < r.CellCount; i++) r.Cells[i] = BlockState.Ok;
            for (int i = 0; i < 31; i++) r.Cells[rnd.Next(r.CellCount)] = BlockState.Slow;
            for (int i = 0; i < 7; i++) r.Cells[rnd.Next(r.CellCount)] = BlockState.Bad;

            int sampleChunks = r.SampleBytes / r.ChunkBytes;
            double chunkMB = r.ChunkBytes / MB, seconds = 0;
            long done = 0, skipped = 0;
            for (int i = 0; i < r.CellCount; i++)
            {
                double speed = 512 + (rnd.NextDouble() - 0.5) * 26;
                if (rnd.Next(14) == 0) speed -= 40 + rnd.NextDouble() * 110;        // worn cells need more read attempts
                byte state = r.Cells[i];
                int read = sampleChunks;
                double t;
                if (state == BlockState.Ok) t = read * chunkMB / speed;
                else
                {
                    int at = 1 + rnd.Next(sampleChunks - 1);                          // which chunk of the sample had the problem
                    read = at + 1;
                    t = read * chunkMB / speed + (state == BlockState.Bad ? 2 + rnd.NextDouble() * 2.5 : 0.5 + rnd.NextDouble() * 0.9);
                    long offset = d.Size / r.CellCount * i / d.LogicalSector * d.LogicalSector + (long)at * r.ChunkBytes;
                    r.AddProblem(offset, r.ChunkBytes, state);
                    if (state == BlockState.Bad) r.BadChunks++; else r.SlowChunks++;
                    skipped += (long)(sampleChunks - read) * r.ChunkBytes;
                    r.ProblemCells++;
                    if (state == BlockState.Bad) r.BadCells++;
                }
                done += (long)read * r.ChunkBytes;
                r.CellSpeed[i] = (float)(read * chunkMB / t);
                seconds += t;
                r.TestedCells++;
            }
            r.SkippedBytes = skipped;
            Finish(r, done, seconds);
            return r;
        }

        static void Finish(TestResult r, long doneBytes, double seconds)
        {
            r.DoneBytes = doneBytes;
            r.Position = r.TotalBytes;
            r.Elapsed = TimeSpan.FromSeconds(seconds);
            r.Started = DateTime.Now.AddSeconds(-seconds - 13);
            r.AverageSpeed = doneBytes / seconds;
            r.CurrentCell = -1;
            r.Finished = true;
        }
    }
}
