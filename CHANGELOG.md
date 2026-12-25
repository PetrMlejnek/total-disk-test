# Changelog

What changed in each version of Total Disk Test. Every version can be downloaded from the [Releases](https://github.com/PetrMlejnek/total-disk-test/releases) page.

Version numbers: the last number rises with small changes and fixes, the middle one with larger changes, and the first one would rise only if the program were reworked as a whole. Newly checked hardware that needs no change to the program is only added to the list of [tested hardware](docs/tested-hardware.md).

## 1.1.1 (2026-12-25)

Version 1.1.0 was the number of the test builds and was never released.

### Added

- **Windows 7 without installing anything.** There are now two files, and each runs on both 64-bit and 32-bit Windows: `TotalDiskTest.exe` for Windows 10 and 11, and `TotalDiskTest-Win7.exe` for Windows 7.
- **Flash drives and memory cards.** The program recognises them and tests them in their own way: the write test reads the data back and compares it, and slow blocks are judged by the pace of the medium.
- **Counterfeit flash drives.** A drive that claims more capacity than it has is named in the result, with an estimate of the real capacity. The full write test proves it; the quick write test places its samples so that it finds the usual kinds of counterfeit within minutes.
- **Very old disks.** Disks from before LBA addressing, which cannot handle large requests, are read and written in small pieces, and the position of their tracks is taken from the disk itself, because Windows reports a made-up geometry for a blank disk. Tried on a 43 MB disk made in 1989; the page [Testing a very old IDE disk](docs/very-old-disks.md) describes how.
- **Twelve more languages**: German, Spanish, French, Italian, Dutch, Polish, Brazilian Portuguese, Russian, Slovak, Ukrainian, Simplified Chinese and Japanese. They are machine translations that no native speaker has reviewed yet; a translation can be corrected or added without building the program.
- **Light and dark look.** A button in the top right corner offers three choices: Same as the system (the default), Light and Dark.
- **Disk self-test.** The SMART tab starts the disk's own short or extended self-test, shows its progress and reads the result, also of a test run earlier by another tool. The result comes from the self-test log of the disk, or from its extended log on disks that keep only that one. Works on SATA and IDE disks, on USB disks whose adapter passes the command on, and on NVMe disks (Windows 10 version 1903 and later).
- **A newly connected disk appears by itself**, without pressing *Reload disks*.
- **Every SMART value is explained in plain words.** Point at a row of the SMART table or click it to read what the value means and when it is a reason to worry.
- **All disks at a glance.** The list of disks marks each disk with the colour of its SMART status. The program reads SMART data of the other disks in the background, never during a test.
- **A long test can run in the background.** The program's taskbar button shows the progress of the test, turns red when a bad block is found and flashes when the test ends.
- **For checking many disks in a row:** the program remembers the tab you used last (for example SMART), and the keys F5 (reload disks), Ctrl+S (save report) and Ctrl+1 to Ctrl+3 (tabs) work.
- **The speed figure is highlighted when something holds the test back**, with the reason: a write cache that is turned off, a slow USB port, or another disk working in the same enclosure.
- **More safeguards before a write test.** The disk the computer starts from cannot be erased, the list of volumes is read again at that moment, and the disk's identity is checked again after the confirmation and right before the partitions are removed.

### Changed

- The map of blocks stays readable on small monitors: one square can stand for several neighbouring blocks, and on low screens the charts shrink instead of the map.
- The write confirmation, the row of test buttons, the result line and the note on the status tile adapt to the length of their texts, so nothing is cut off in any language or on a small monitor.
- *Reload disks* keeps the test results when the same disk is still selected.
- SSD life on WD and SanDisk SSDs, which report the percentage used and not the percentage left.
- Power-on hours on old Maxtor disks (which count minutes) and some Fujitsu disks (which count seconds).
- A temperature attribute below its threshold no longer counts as a failure.
- SMART data that could not be read at the first attempt is tried again.
- An unexpected error in the program is reported in plain words instead of a Windows crash dialog.
- The README is shorter; the details of the tests and the list of tested hardware moved to their own pages.

## 1.0.3 (2026-12-21)

- Both tests in sequence on a hard disk now write first and read second, so that the read test really reads the whole surface.
- The read test says when a large part of the disk was empty space that the disk answered for without reading.

## 1.0.2 (2026-12-20)

- A single uncorrectable error that the disk has since dealt with no longer means Caution.

## 1.0.1 (2026-12-20)

- Fixed a false Caution status and wrong power-on hours on Intel 520 SSDs.

## 1.0.0 (2026-12-20)

- First released version: disk status from SMART, temperature, load, power-on count and hours, SSD life, quick and full surface tests with a block map, continuing a test after a disconnection, retesting slow and bad blocks, a text report, Czech and English.
