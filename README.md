# Total Disk Test

**A free HDD and SSD health check for Windows: SMART status, temperature, and a surface test with a map of bad blocks. One small file, nothing to install.**

[![Latest release](https://img.shields.io/github/v/release/PetrMlejnek/total-disk-test)](https://github.com/PetrMlejnek/total-disk-test/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/PetrMlejnek/total-disk-test/total)](https://github.com/PetrMlejnek/total-disk-test/releases)
[![License: MIT](https://img.shields.io/github/license/PetrMlejnek/total-disk-test)](LICENSE)

**[Download](https://github.com/PetrMlejnek/total-disk-test/releases/latest)** · **English** · [Česky](README.cs.md)

![Total Disk Test showing a failing hard disk: status Bad, and a full read test with bad and slow blocks](docs/screenshot-failing-hdd.png)

*A failing hard disk: its own health data says Bad, and the full read test found unreadable blocks (red) and slow ones (orange). The picture shows made-up example data, not a real disk.*

Total Disk Test reads the disk's own health data (SMART), watches its temperature and load, and tests the surface by reading or writing it. It is a single small program with nothing to install. The interface comes in 14 languages.

- Says **Good, Caution or Bad** in plain words and names the reason, instead of leaving you with a table of numbers.
- A **quick test** in about a minute, a **full test** of every sector when you need to be sure. A map shows where the bad and slow blocks are.
- Tells a **counterfeit flash drive**, one that claims more capacity than it has, from a real one (new in version 1.1.1).
- Works with **SATA, NVMe, USB enclosures, flash drives and memory cards**, and with **IDE disks back to 1989**.
- **Windows 7 to 11**, 32-bit and 64-bit. Never connects to the internet. Open source under the MIT license.

> **The write test erases the disk.** A read test changes nothing on the disk. The write test removes all partitions and overwrites data, so use it only on a disk whose contents you no longer need. Details are under [Write test](docs/surface-tests.md#write-test).

## What it shows

- **Disk status**: Good, Caution or Bad, worked out from SMART data, with the reason in plain words. Works with SATA, USB and NVMe disks.
- **All disks at a glance**: the list of disks marks each one with the colour of its status, so you see a problem without selecting every disk.
- **Temperature**: the current value and a chart that keeps updating, so you can watch the disk warm up during a test.
- **Disk load**: a chart with a percentage and the read and write speed, like Windows Task Manager.
- **Power-on count** and **power-on hours**.
- **SSD life remaining** and **total data written** (SSDs only).
- **All SMART attributes** with values, thresholds and a status for each one, marked with a green, orange or red square so that a problem stands out at a glance. **Each value is explained in plain words**: point at a row or click it to read what it means and when to worry.
- **The disk's own self-test**, short and extended: the program starts it, shows its progress and reads the result, also of a test that another tool ran earlier. See [Disk self-test](#disk-self-test).
- **A warning about a slow USB port**: when a USB disk is connected through USB 2.0, the program says so and recommends a faster port, because the test would take needlessly long.
- **A note when the disk has its write cache turned off**: such a disk writes several times slower than it reads. It is a setting, not a fault, and the program says so and tells where in Windows to turn it on, so that a slow write test does not look like a failing disk.
- **The speed is highlighted when something holds the test back**: during a test the speed figure turns orange when the test runs slower than the disk can go, and a line under it says why: the write cache is turned off, the disk hangs on a slow USB port, or another disk in the same enclosure is working at the same time. In a full write test on a hard disk the program compares writing with the speed at which the same disk reads in the same place; green means the two match.

![Total Disk Test showing a worn-out SSD: status Bad, 3 % of life remaining, and a quick read test with bad and slow blocks](docs/screenshot-failing-ssd.png)

*A worn-out SSD with 3 % of its life left, after a quick read test. This picture also shows made-up example data.*

![Total Disk Test in the dark look: the SMART table of a failing hard disk](docs/screenshot-dark.png)

*The dark look, here with the SMART table of the failing hard disk from the first picture.*

## Surface tests

| | Quick test | Full test |
|---|---|---|
| What it checks | 2,500 samples spread evenly over the whole disk | Every sector |
| How long it takes | Seconds to minutes | Hours |
| When to use it | First look: a badly damaged disk shows up at once | Before you trust the disk with data |

Either scope can run as a **read test**, a **write test**, or **both in sequence**. A test can be stopped at any time; on a failing disk the stop takes effect when the request in progress returns, which can take a while.

The map shows each block in green (fine), orange (slow), red (error), blue (being tested now) or grey (not tested yet).

**The details** are on the page [Surface tests in detail](docs/surface-tests.md): the order of both tests, slow media, what happens when a disk is failing or disconnects, retesting slow and bad blocks, and what exactly the read test and the write test do.

## Disk self-test

The SMART tab has a row *Disk self-test* with the buttons *Short*, *Extended* and *Stop*. A self-test is a check that the disk runs by itself, with its own electronics; the program only starts it and reads the result. The data on the disk is not changed.

- **Short** takes a minute or two and checks the electronics, the mechanics and a small part of the surface.
- **Extended** reads the whole surface. The button says how long it takes; the time comes from the disk (about half an hour on an SSD, many hours on a large hard disk).

The test runs inside the disk, so you can keep working and you can even close the program: the next time, the row shows how the test ended, also when another tool started it. Switching the computer off interrupts the test. Do not run a self-test together with a surface test; they would only slow each other down.

**How it differs from a surface test.** In a self-test the disk judges itself and reports a single result: no errors, or which part failed and, for an unreadable place, the first bad sector. It shows no map, no speeds and no slow blocks, and it never writes. A self-test typically ends at the first unreadable place it finds, so it names only that one; a surface read test goes on and shows all of them on the map. A surface test is done by the program through the same path your data takes, so it also catches a bad cable, port or adapter. A failed self-test is shown in red in its row; the status tile keeps showing the SMART status.

**Limits.** Flash drives, memory cards and very old disks have no self-test, and some USB adapters do not pass the command on; the row then says so. A few disks do not record when a test ran (seen on an Intel 520 SSD); the row then shows the result without its age. For NVMe disks Windows allows the self-test from Windows 10 version 1903, and once a self-test has been started, it lets the next one start only about ten minutes later (stopping a running test works at once); the program says so when that happens.

## Download and run

1. Download the program from the [Releases](https://github.com/PetrMlejnek/total-disk-test/releases) page: `TotalDiskTest.exe` for Windows 10 and 11, or `TotalDiskTest-Win7.exe` for Windows 7. You can also build it yourself, see [Building from source](#building-from-source).
2. Run it. The program is not digitally signed, so Windows may show the warning "Windows protected your PC" the first time you run a downloaded copy: choose **More info** and then **Run anyway**. If you want to be sure the file is the published one, compare its SHA-256 checksum with the one in the release notes (in a command prompt: `certutil -hashfile TotalDiskTest.exe SHA256`). Windows then asks for administrator rights, which the program needs to read SMART data and to access the disk directly. If you decline, it still starts, but it cannot run surface tests and for most disks cannot read SMART data.
3. Pick a disk at the top.

The bottom line of the window shows the program's version and author. **Download updates** there opens the Releases page in your browser. To update, download the newer `TotalDiskTest.exe` and replace the old file; your language setting is kept. The program itself never connects to the internet. The version is also written at the top of every saved report.

Requirements: Windows 7 or newer, 64-bit or 32-bit. There is nothing to install: the program uses the .NET Framework that Windows already has. From version 1.1.1 there are two files, and each serves both 64-bit and 32-bit Windows:

- `TotalDiskTest.exe` for Windows 10 and 11. It uses .NET Framework 4.x. So far it has been tried on Windows 11, not yet on Windows 10.
- `TotalDiskTest-Win7.exe` for Windows 7. It is the same program built for .NET Framework 3.5, which Windows 7 has built in, so it should need no updates and no internet connection there. That has not been confirmed on a freshly installed Windows 7 yet, see below.

Earlier versions have one file and need 64-bit Windows 10 or 11.

`TotalDiskTest.exe` runs on Windows 7 too, but only after .NET Framework 4.8 is installed there, and a freshly installed Windows 7 needs further updates before that installer will run. Both files have been tried on one real Windows 7 computer, which already had .NET Framework 4.8 installed by the time the Windows 7 file was run on it. Neither file has been tried on Windows 8 or 8.1. See [Project status](docs/tested-hardware.md).

## How to check a disk

1. Select the disk and look at **Disk status**. Bad means the disk should not be used for anything you care about.
2. Run the **quick read test**. Red blocks or many orange ones mean the disk is damaged. If the test ends early by itself, the disk is faulty or badly connected: try another cable, enclosure or port once, and if the result is the same, stop using the disk.
3. If the quick test is clean and you want to be sure, run the **full read test**.
4. For an empty disk, or one you are about to wipe anyway, **both tests in sequence** are the most thorough check: a hard disk is written and then read as a whole, and on an SSD the written data is read back and compared.
5. If a test ends with only a few slow or bad blocks, use **Retest slow and bad blocks** to see whether they repeat.

**Test one disk at a time**, above all when one of the disks may be faulty. A failing disk that hangs on an unreadable place can hold up other disks in the same enclosure or dock for seconds, and sometimes also disks on the same USB controller. A healthy disk tested next to it then shows slow blocks or drops out, and its result says more about its neighbour than about the disk itself. If that may have happened, test the disk again on its own. Testing two disks at once in one two-bay enclosure also saves little time: the disks often share one bridge chip and then each runs at about half its speed.

During a test the program's button on the Windows taskbar shows the progress (in red once a bad block is found) and flashes when the test ends, so a long test can run in the background.

**Save report…** writes a text report with the disk's details, SMART attributes and test results.

**Checking many disks in a row?** A disk you connect while the program is running appears by itself and is selected, unless test results are on the screen. The program remembers the tab you used last, so it can stay on SMART. Keys: F5 reloads the disks, Ctrl+S saves the report, Ctrl+1 to Ctrl+3 switch the tabs. A disk without SMART (very old disks, many flash drives) shows the status Unknown: there only a surface test can tell you its condition.

## Understanding the result

**Disk status**

- **Good**: SMART reports no problem. A line under the status may still carry a note, see uncorrectable errors below.
- **Caution**: the disk still works, but shows signs of wear or damage. Examples: reallocated or pending sectors on a hard disk, an SSD with 10 % of its life or less remaining, repeated or growing uncorrectable errors. Back up your data and plan a replacement.
- **Bad**: a critical attribute has reached the limit set by the manufacturer, an SSD has 5 % of its life or less remaining, or an NVMe disk reports a critical warning. Stop relying on the disk.
- **Unknown**: the disk or its USB adapter does not provide SMART data. Flash drives and memory cards never do; only a surface test says something about them.

**Uncorrectable errors**

A disk counts how many times in its whole life it could not read data back correctly. SATA disks report the number as uncorrectable errors (SMART attribute BB), NVMe disks as data integrity errors. The counter never resets, so a single error may be years old. No standard sets a limit for it, so the program uses its own rule:

- Fewer than 10 errors: the status stays **Good**, and the number is shown under it as "Isolated uncorrectable errors" or, on an NVMe disk, "Isolated data integrity errors". Hover over the status for an explanation. Keep a backup and run a full read test.
- 10 errors or more: **Caution**.
- Any number that grows while the program is watching the disk: **Caution**, whatever the count. A test also reports it if the counter rose while it ran.

The program does not remember the number between runs. To see whether it grows over weeks, save a report now and compare it with a later one.

Some older disks store two numbers side by side in this attribute, so the value read as one number runs into millions while the disk itself still rates the attribute close to full marks. From version 1.1.1 the program takes only the first of the two (the lower 16 bits) as the number of errors in that case, and shows the whole value next to it in the SMART table and in the explanation. This was seen on one disk, a Samsung SP2514N, see [Disks it has been tried on](docs/tested-hardware.md#disks-it-has-been-tried-on); that the first number is the count of errors is an assumption.

Sectors that a hard disk cannot read right now are a different matter: pending and uncorrectable sectors mean **Caution** from the first one.

**Things worth knowing**

- A clean quick test covers only samples. Run the full test before you trust the disk.
- On a flash drive or memory card, only the full write test proves that the capacity is real, because only it writes every place and reads it back.
- On an SSD, a read test truly checks only the areas that hold data. Empty areas are answered by the disk's controller without reading the memory cells. The write test, which compares what it reads back, covers the whole SSD.
- The same holds for hard disks that support the TRIM command, as many newer disks with shingled recording (SMR) do. Empty areas are answered without reading the platters, so a read test of such a disk can run faster than the disk can really read, and it proves little. Both tests in sequence solve this on a disk you can wipe: once every place holds data, the read test really reads it.
- The program says when this happened. A read test notes which places returned nothing but zeros. On a hard disk it then measures how quickly the disk answers there: a real read has to move the heads and wait for the platters to turn, which takes several milliseconds, so an answer in a fraction of that time did not come from the platters. On an SSD nothing can be measured, so the program goes by whether the disk supports TRIM. The result then says how much of the disk was such empty space. On a hard disk, when it is most of the disk, the result is a warning instead of "finished without errors". An SSD keeps no memory cells for its free space, so there is nothing to read there and all stored data was read; on an SSD the result is a warning only when the whole disk is empty and the test therefore checked nothing. The map still shows these blocks as OK.
- A test that finds no errors does not make a disk with the status **Bad** healthy. The result is then a warning instead of "finished without errors", and it names the reason from the SMART data. A worn-out SSD shows why: it can read back what was written a moment ago and still lose data that was written long ago. On one real worn-out SSD the old data could no longer be read, and a full write test right after that passed without an error.
- No test can promise that a disk will not fail tomorrow. Keep backups.

## Light and dark look

The button with the half-filled circle in the top right corner, next to the language selector, offers three choices: Same as the system, Light and Dark. The first one is the default: the program follows the setting of Windows (Windows 10 and 11; older systems start light). The look cannot be changed while a test is running. On Windows 7 and 8 the window's title bar and scroll bars stay light, because those systems have no dark version of them.

## Language

The language selector is in the top right corner. The program comes in Czech, English, German, Spanish, French, Italian, Dutch, Polish, Brazilian Portuguese, Russian, Slovak, Ukrainian, Simplified Chinese and Japanese. On first start it follows the Windows display language; where it has no translation for that language, it uses English. Your choice is saved in `%APPDATA%\TotalDiskTest\settings.ini`.

Czech and English are written by the author. The other languages are machine translations that no native speaker has reviewed yet, so corrections are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md#translations). A text that a translation lacks is shown in English.

## Command line

| Option | What it does |
|---|---|
| `--report <file>` | Writes a text overview of all disks to the file and exits without opening a window. Like the window, it needs administrator rights for SMART data: started without them, it restarts itself as administrator, so the file may appear a moment after the command returns. |
| `--lang <code>` | Uses the given language for this run, for example `--lang de`. |
| `--theme light`, `--theme dark` | Uses the given look for this run. |

Other options exist for development and testing. They are listed in [CONTRIBUTING.md](CONTRIBUTING.md).

## Building from source

No development tools are needed. The build uses the C# compiler that ships with Windows.

```
build.cmd
```

This produces `TotalDiskTest.exe` next to the script, and `TotalDiskTest-Win7.exe` as well if the computer has the .NET Framework 3.5 files (the Windows feature ".NET Framework 3.5"); without them the second file is skipped.

## Project status

The program is tried on real disks, and the list of what has and has not been checked is public: the page [What has been tested](docs/tested-hardware.md) names the disks, connections and Windows versions it has been tried on so far.

In short: hard disks from 43 MB to 8 TB, SSDs, SATA, NVMe, USB and IDE connections, Windows 11 and 32-bit Windows 7. It has not been tried on Windows 10 yet. Flash drives have been tried on two real ones; a counterfeit flash drive has been checked on imitations only so far.

Have a disk from the 1980s or the early 1990s? The page [Testing a very old IDE disk](docs/very-old-disks.md) describes step by step how a 43 MB disk made in 1989 was tested on 32-bit Windows 7.

## Contributing

Bug reports, ideas and pull requests are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md) first. The project is maintained by [Petr Mlejnek](https://github.com/PetrMlejnek), who decides what gets merged.

The tool was inspired by CrystalDiskInfo, HD Tune and HDDScan, and aims to be simpler to use.

## Supporting the author

The program is free and stays free: nothing is locked and it never asks for money by itself. If it helped you, you can thank its author with a voluntary contribution at [ko-fi.com/petrmlejnek](https://ko-fi.com/petrmlejnek). The same link, **Support the author**, is in the bottom line of the window. A contribution is a thank-you; it does not buy support or a warranty.

## License

[MIT](LICENSE). The software is provided without warranty of any kind. You use it at your own risk, in particular the write test.

The license does not cover the program's icon. The mark it shows is based on a trademark of Petr Mlejnek and may not be used anywhere else. Details are in [TRADEMARK.md](TRADEMARK.md).
