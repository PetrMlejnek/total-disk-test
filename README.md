# Total Disk Test

A small Windows tool that tells you in plain language whether a hard disk or SSD is still healthy and safe to use.

**English** · [Česky](README.cs.md)

![Total Disk Test showing a failing hard disk: status Bad, and a full read test with bad and slow blocks](docs/screenshot-failing-hdd.png)

*A failing hard disk: its own health data says Bad, and the full read test found unreadable blocks (red) and slow ones (orange). The picture shows made-up example data, not a real disk.*

Total Disk Test reads the disk's own health data (SMART), watches its temperature and load, and tests the surface by reading or writing it. It is a single small program with nothing to install. The interface is in English and Czech.

> **The write test erases the disk.** Reading is always safe. The write test removes all partitions and overwrites data, so use it only on a disk whose contents you no longer need. Details are under [Write test](#write-test).

## What it shows

- **Disk status**: Good, Caution or Bad, worked out from SMART data. Works with SATA, USB and NVMe disks.
- **Temperature**: the current value and a chart that keeps updating, so you can watch the disk warm up during a test.
- **Disk load**: a chart with a percentage and the read and write speed, like Windows Task Manager.
- **Power-on count** and **power-on hours**.
- **SSD life remaining** and **total data written** (SSDs only).
- **All SMART attributes** with values, thresholds and a status for each one.
- **A warning about a slow USB port**: when a USB disk is connected through USB 2.0, the program says so and recommends a faster port, because the test would take needlessly long.

![Total Disk Test showing a worn-out SSD: status Bad, 3 % of life remaining, and a quick read test with bad and slow blocks](docs/screenshot-failing-ssd.png)

*A worn-out SSD with 3 % of its life left, after a quick read test. This picture also shows made-up example data.*

## Surface tests

| | Quick test | Full test |
|---|---|---|
| What it checks | 2,500 samples spread evenly over the whole disk | Every sector |
| How long it takes | Seconds to minutes | Hours |
| When to use it | First look: a badly damaged disk shows up at once | Before you trust the disk with data |

Either scope can run as a **read test**, a **write test**, or **both in sequence** (read first, then write). A test can be stopped at any time.

Progress is drawn as a map of 2,500 blocks:

| Colour | Meaning |
|---|---|
| Green | Read or written without a problem |
| Orange | Worked, but slowly (one piece of up to 1 MB took more than 500 ms) |
| Red | Error |
| Blue | Being tested now |
| Grey | Not tested yet |

Under the map is a chart of the speed along the disk, from its start to its end.

### When the disk is clearly failing

A failing disk can take many seconds to answer a single request, so a test that waits for every piece would run for hours. The program does not make you wait for a result that is already clear:

- The quick read test skips the rest of a sample as soon as one piece of it is slow or unreadable.
- A quick test **ends by itself** when at least half of the blocks tested so far (and at least 20 of them) are slow or bad, or when 50 blocks are bad. The result then says that the disk is faulty or badly connected.
- A full test keeps running, because you asked for the whole surface, but it tells you that the result is already clear and that you can stop it.
- When both tests run in sequence and the read test ends early, the write test is not started.

Before and after each test the program also notes the SMART error counters (reallocated, pending and uncorrectable sectors, uncorrectable errors, NVMe media errors). If any of them rose during the test, the result says so.

### When the disk disconnects during a test

A disk on a USB cable, in an enclosure or in a dock can drop out for a moment and come back: a loose cable, a weak power supply, or trouble with another disk in the same enclosure. The test does not end at that point:

- It waits up to 60 seconds for the disk to return. The status line counts the seconds down, and the log records where the disk dropped out.
- When the disk is back, the program makes sure that it is the same disk. Its model, serial number, size and connection have to match, and so does a piece of data the test remembers from it (data read before the dropout, or data the write test had already written). Windows may give the returned disk a different number; the program follows it. If the program cannot be sure, the test ends. A write test never continues on a disk it cannot identify, and it does not continue at all on a disk that reports no serial number.
- The place where the disk dropped out is tried once more. If it passes, the test goes on. If the disk drops out again at the same place, the place is marked as bad and the test moves on.
- If the disk does not come back within 60 seconds, or drops out more than 10 times in one test, the test ends and says where.

A test during which the disk disconnected never counts as clean, even when every place passed in the end. The result says how many times the disk dropped out and where. The cause may be the disk, but just as well its connection, so repeat the test with another cable, enclosure or port.

### Retesting slow and bad blocks

When a test ends with a few slow or bad blocks, you do not have to run it all again. The **Retest slow and bad blocks** button repeats the test only at the places the finished test marked. The number on the button says how many there are.

- It belongs to the test shown in the map (**Show map: read / write**, under the map) and is the same kind of test: after a read test it reads, after a write test it writes. A write retest asks for the same confirmation as a write test and, like it, removes all partitions.
- Each place is tried three times and the worst result counts. A place that fails is not tried again: waiting for an unreadable sector takes long, and the result is already clear. On an SSD every attempt writes differently marked data, reads it back and compares it.
- The map keeps the rest of the original test and repaints only the retested blocks. The report contains both the original test and the retest.
- If some places are slow or bad again, the button stays available for another round.

| Result of the retest | What it means |
|---|---|
| All places passed, and the first test found them only slow | Most likely a momentary delay (the disk or the computer was busy), not a faulty spot. |
| Slow again at the same place | The disk probably has a weak spot there. Keep an eye on SMART and keep a backup. |
| Bad again | The disk is not reliable. |
| Passed now, but the first test reported an error there | A place that fails once and passes another time is unstable. Do not rely on the disk. |

The program remembers the places (up to 5,000 per test) only while the disk stays selected. They are forgotten when you select another disk, reload the list of disks or close the program.

### Read test

Reads the data and reports places that cannot be read or that respond slowly. It changes nothing on the disk and also works on the disk Windows runs from.

### Write test

**The write test destroys all data on the disk.** Even the quick write test, which overwrites only samples, removes all partitions and the file system.

- On a hard disk it writes zeros.
- On an SSD it writes random data, then reads the data back and compares it, and finally releases the whole disk with the TRIM command. A full write uses up one of the several hundred to several thousand rewrite cycles an SSD can take.
- After the test the disk is empty. Initialize and format it in Windows Disk Management before using it again.

Safeguards:

- The write test is not offered for the disk that holds Windows or for the disk the program runs from.
- Before it starts, a dialog shows the disk's model, capacity, serial number and volumes, and you have to tick a box confirming that the data will be erased.

## Download and run

1. Download `TotalDiskTest.exe` from the [Releases](https://github.com/PetrMlejnek/total-disk-test/releases) page. You can also build it yourself, see [Building from source](#building-from-source).
2. Run it. The program is not digitally signed, so Windows may show the warning "Windows protected your PC" the first time you run a downloaded copy: choose **More info** and then **Run anyway**. If you want to be sure the file is the published one, compare its SHA-256 checksum with the one in the release notes. Windows then asks for administrator rights, which the program needs to read SMART data and to access the disk directly. If you decline, it still starts, but it cannot run surface tests and for most disks cannot read SMART data.
3. Pick a disk at the top.

The bottom line of the window shows the program's version and author. **Download updates** there opens the Releases page in your browser. To update, download the newer `TotalDiskTest.exe` and replace the old file; your language setting is kept. The program itself never connects to the internet. The version is also written at the top of every saved report.

Requirements: 64-bit Windows 10 or 11. The program uses .NET Framework 4.x, which is part of Windows, so there is nothing to install.

## How to check a disk

1. Select the disk and look at **Disk status**. Bad means the disk should not be used for anything you care about.
2. Run the **quick read test**. Red blocks or many orange ones mean the disk is damaged. If the test ends early by itself, the disk is faulty or badly connected: try another cable, enclosure or port once, and if the result is the same, stop using the disk.
3. If the quick test is clean and you want to be sure, run the **full read test**.
4. For an empty disk, or one you are about to wipe anyway, the **write test** is the most thorough check.
5. If a test ends with only a few slow or bad blocks, use **Retest slow and bad blocks** to see whether they repeat.

**Test one disk at a time**, above all when one of the disks may be faulty. A failing disk that hangs on an unreadable place can hold up other disks in the same enclosure or dock for seconds, and sometimes also disks on the same USB controller. A healthy disk tested next to it then shows slow blocks or drops out, and its result says more about its neighbour than about the disk itself. If that may have happened, test the disk again on its own.

**Save report…** writes a text report with the disk's details, SMART attributes and test results.

## Understanding the result

**Disk status**

- **Good**: SMART reports no problem. A line under the status may still carry a note, see uncorrectable errors below.
- **Caution**: the disk still works, but shows signs of wear or damage. Examples: reallocated or pending sectors on a hard disk, an SSD with 10 % of its life or less remaining, repeated or growing uncorrectable errors. Back up your data and plan a replacement.
- **Bad**: a critical attribute has reached the limit set by the manufacturer, an SSD has 5 % of its life or less remaining, or an NVMe disk reports a critical warning. Stop relying on the disk.
- **Unknown**: the disk or its USB adapter does not provide SMART data.

**Uncorrectable errors**

A disk counts how many times in its whole life it could not read data back correctly. SATA disks report the number as uncorrectable errors (SMART attribute BB), NVMe disks as data integrity errors. The counter never resets, so a single error may be years old. No standard sets a limit for it, so the program uses its own rule:

- Fewer than 10 errors: the status stays **Good**, and the number is shown under it as "Isolated uncorrectable errors" or, on an NVMe disk, "Isolated data integrity errors". Hover over the status for an explanation. Keep a backup and run a full read test.
- 10 errors or more: **Caution**.
- Any number that grows while the program is watching the disk: **Caution**, whatever the count. A test also reports it if the counter rose while it ran.

The program does not remember the number between runs. To see whether it grows over weeks, save a report now and compare it with a later one.

Sectors that a hard disk cannot read right now are a different matter: pending and uncorrectable sectors mean **Caution** from the first one.

**Things worth knowing**

- A clean quick test covers only samples. Run the full test before you trust the disk.
- On an SSD, a read test truly checks only the areas that hold data. Empty areas are answered by the disk's controller without reading the memory cells. The write test, which compares what it reads back, covers the whole SSD.
- No test can promise that a disk will not fail tomorrow. Keep backups.

## Language

The language selector is in the top right corner. On first start the program follows the Windows display language: Czech for Czech and Slovak, English otherwise. Your choice is saved in `%APPDATA%\TotalDiskTest\settings.ini`.

## Command line

| Option | What it does |
|---|---|
| `--report <file>` | Writes a text overview of all disks to the file and exits without opening a window. |
| `--lang en` or `--lang cs` | Uses the given language for this run. |

Other options exist for development and testing. They are listed in [CONTRIBUTING.md](CONTRIBUTING.md).

## Building from source

No development tools are needed. The build uses the C# compiler that ships with Windows.

```
build.cmd
```

This produces `TotalDiskTest.exe` next to the script.

## Project status

Version 1.0.0 is the first released version. What has been checked so far, and what has not:

| Area | Status |
|---|---|
| SMART, temperature and load on hard disks and SSDs connected by SATA, NVMe and USB 3 | Checked on the real disks listed below |
| Quick read test on an NVMe SSD and on a hard disk | Checked on real disks |
| Early end of the quick read test on a failing disk | Checked on a real worn-out SATA SSD: the test ended by itself after about a minute, where it would otherwise have run for hours |
| Early end of the quick write test, the advice shown during a full test, the report of SMART counters that rose during a test | Checked on a test image file and against made-up data, not on a real failing disk |
| Quick write test on a hard disk | Checked on a real disk |
| Write test with read-back comparison (SSD mode) | Checked on a test image file, including detection of deliberately corrupted data |
| Quick write test on a real SSD, with read-back comparison and TRIM | Checked on a real SATA SSD: 31.5 GB written and compared without a mismatch. The disk accepted the TRIM command; that it really released the blocks was not checked separately. |
| Full write test on a real SSD | Checked on a real 256 GB SATA SSD in a USB 3 enclosure: the whole surface was written and compared in 2 h 54 min without a mismatch or a bad block. 3 blocks answered slowly, and the result said so. That run shared the computer with a test of a faulty hard disk. A second full write test of the same SSD, run while the faulty disk was idle, ended without a bad or a slow block, so the slow blocks most likely came from the faulty disk, see [Test one disk at a time](#how-to-check-a-disk). On a second SSD (Intel 520, 60 GB), tested while another disk was being read on the same computer, the full write test reported one bad block. The disk's SMART data showed no error afterwards, and a retest of that block and a quick test both passed, so the error did not repeat. Its cause is not known. |
| Full read test over a whole real disk | Checked on a real 160 GB hard disk and on two real SATA SSDs (256 GB and 60 GB) |
| Full write test over a whole real disk | Checked on a real 160 GB hard disk: the whole surface was written in 1 h 42 min without an error (hard disk mode, so without read-back comparison) |
| SSD life and total written on SATA SSDs (the meaning of these attributes differs between manufacturers) | Checked on two real SATA SSDs (a Kingston and a Samsung made for PC manufacturers, which reports both values differently from retail Samsung disks). On a third one (2-Power) life remaining is worked out indirectly and the unit of total written was measured with a full write test, see below. On a fourth one (Intel 520) life remaining, total written and power-on hours agree with CrystalDiskInfo, and the unit of total written was measured during a write test, see below. Other manufacturers only against made-up data |
| Continuing a test after the disk disconnects and returns | Checked with simulated disconnections only: on test image files (read test, write test, write test with read-back comparison, a disk that does not return, a disk that returns with different contents) and in quick read tests of two real internal disks (an NVMe SSD and a SATA hard disk), where finding the disk again and checking its contents ran against real hardware. A real disconnection of a USB disk has not been seen with this version yet. |
| Retest of slow and bad blocks | Checked on test image files with simulated slow and bad places: read test, write test, write test with read-back comparison, a retest stopped halfway, a disconnection during a retest, a retest of a retest. On a real disk it has been tried once: a full read test of a real SATA SSD (Intel 520) reported 17 slow blocks, and the retest read each of them three times without a delay. After a full write test of the same disk reported one bad block, the retest of that block passed too. A retest in which a block fails again has not been seen on a real disk yet. |
| Links in the bottom line of the window (updates, project page, support) | Appearance checked. Opening them in a browser has not been tried yet. |
| USB 2.0 warning on a real slow port | Not checked yet, only simulated |
| Windows 10, display scaling other than 100 % | Not checked yet |

### Disks it has been tried on

| Disk | Connection | What was checked |
|---|---|---|
| Toshiba HDWD130 (3 TB hard disk) | SATA | SMART data, temperature, power-on count and hours |
| Seagate ST6000DM003 (6 TB hard disk) | SATA | SMART data, temperature, power-on count and hours |
| Seagate ST3000DM001 (3 TB hard disk) | SATA | SMART data, temperature, power-on count and hours |
| Samsung SSD 990 PRO 4TB | NVMe | SMART data, temperature, life remaining and total written |
| Samsung SSD 970 EVO 500GB | NVMe | SMART data, temperature, life remaining and total written |
| Seagate ST3160212AS (160 GB hard disk) | USB 3 | SMART data; quick read and quick write tests; full read test and full write test |
| Seagate ST8000NE001 (8 TB hard disk) | USB 3 | SMART data, temperature, power-on count and hours |
| Samsung MZ7LN128HAHQ (128 GB SATA SSD) | USB 3 | SMART data, life remaining and total written; quick read test; quick write test with read-back comparison and TRIM |
| Kingston SUV400S37120G (120 GB SATA SSD, worn out) | USB 3 | SMART data, life remaining and total written; early end of the quick read test |
| 2-Power SSD2042B (256 GB SATA SSD; reports itself as SSDSW256GBS33QIRTH) | USB 3 | SMART data, temperature, power-on count and hours; life remaining and total written, see the note below; full read test; full write test with read-back comparison |
| Intel SSDSC2CW060A3 (60 GB SATA SSD, 520 series) | USB 3 | SMART data, power-on count and hours, life remaining and total written, all compared with CrystalDiskInfo, see the note below; full read test; full write test with read-back comparison; retest of slow blocks and of one bad block |
| Western Digital WD10SPZX (1 TB hard disk, 5400 rpm) | USB 3 | SMART data, temperature, power-on count and hours, compared with CrystalDiskInfo; status Good with a note about one isolated uncorrectable error |

"Checked" here means that the values the program showed were plausible and consistent with each other and with the disk's type and age. With two exceptions, the Intel 520 described below and the WD10SPZX, which were compared with CrystalDiskInfo, they were not compared with another diagnostic tool.

The 2-Power disk is a special case. Its maker publishes no description of its SMART attributes, and the smartmontools drive database does not know the disk either. The program takes its life remaining from attribute A9, but only because that value agrees with the erase counts the disk reports in attributes A3, A4 and A6. For any disk of an unknown make where these do not agree, life remaining is not shown.

Total written comes from attribute F1. That this disk counts it in gibibytes was measured: a full write test wrote the whole capacity (238.5 GiB) and the counter rose by 238. For another disk of an unknown make with the same set of attributes, total written is shown only if it does not contradict the wear the disk reports; otherwise it is left out.

The Intel 520 is a special case too. Its controller (SandForce) reports a read error rate under attribute BB, which is named Uncorrectable Error Count. The large number in that attribute is not a number of errors but the number of sectors read since the disk was switched on: after a full read test it was just above the number of sectors the disk has, and it did not move while the disk was only written to. Version 1.0.0 took it for errors and showed the status Caution for a healthy disk. From version 1.0.1 the program takes the number of errors from the upper part of the value, where the description of SandForce attributes puts it. That part has only been seen at zero, so what the program shows for real errors on such a disk is not checked. The disk also adds 894,803 to its power-on hours. The program subtracts that, and the result agrees with CrystalDiskInfo, as do life remaining and total written. That the disk counts total written in units of 32 MiB was measured: while a write test wrote 17.6 GB, the counter rose by 525 units, which is 17.6 GB.

Reports from other hardware are very welcome, see below.

## Contributing

Bug reports, ideas and pull requests are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md) first. The project is maintained by [Petr Mlejnek](https://github.com/PetrMlejnek), who decides what gets merged.

The tool was inspired by CrystalDiskInfo, HD Tune and HDDScan, and aims to be simpler to use.

## Supporting the author

The program is free and stays free: nothing is locked and it never asks for money by itself. If it helped you, you can thank its author with a voluntary contribution at [ko-fi.com/petrmlejnek](https://ko-fi.com/petrmlejnek). The same link, **Support the author**, is in the bottom line of the window. A contribution is a thank-you; it does not buy support or a warranty.

## License

[MIT](LICENSE). The software is provided without warranty of any kind. You use it at your own risk, in particular the write test.

The license does not cover the program's icon. The mark it shows is based on a trademark of Petr Mlejnek and may not be used anywhere else. Details are in [TRADEMARK.md](TRADEMARK.md).
