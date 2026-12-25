# Testing a very old IDE disk

[← Back to the main page](../README.md) · **English** · [Česky](very-old-disks.cs.md)

This page describes how two disks from the dawn of IDE were tested with Total Disk Test: a **Conner CP-344** (43 MB, made in 1989) and a **Maxtor 7080AT** (80 MB, made in 1991). Both are older than SMART, and the Conner is older than LBA addressing. Both passed a full write test and a full read test of the whole surface.

It is a record of what worked on one computer, not a guarantee for every old disk. What was not verified is marked as such.

## What was used

- **A computer with an IDE port on the motherboard.** Here a desktop from about 2006 (Pentium D), with the system on a SATA SSD.
- **32-bit Windows 7** and `TotalDiskTest-Win7.exe`, which runs on a clean Windows 7 without installing anything.
- **An ordinary IDE ribbon cable**, the disk's jumper set to a single (master) drive.

A disk this old was not tried through an IDE to USB adapter. With newer IDE disks one such adapter kept disconnecting, so the IDE port on the motherboard is the safer way.

## Before you start

- **Never connect or disconnect an IDE disk while the computer is on.** Unlike SATA and USB, the IDE connector has no protection for that, and the disk or the port can be damaged.
- **Check the boot order.** With an old disk attached, the computer may try to start from it and stop with "Missing operating system". Set the system disk first in the BIOS.
- **Leave the DMA setting of the port alone.** On this motherboard the BIOS froze whenever that option was changed with a disk without DMA attached.
- For the Conner, LBA/Large Mode and SMART were set to Disabled for that port in the BIOS. Whether this is needed was not verified. Set both back to Auto before you attach a newer disk.

## If Windows starts normally with the disk attached

The Maxtor 7080AT needed nothing special: Windows 7 started, the program listed the disk with the status Unknown (the disk has no SMART), and both full tests ran. Go straight to [Running the tests](#running-the-tests).

## If Windows stays at the startup logo

With the Conner attached, Windows 7 stayed at the startup logo for an hour with the disk light on. Windows waits for every disk when it starts. The way around it is to switch the IDE port off in Windows, start with the disk attached, and switch the port on only when Windows is running.

**1. Find the right IDE channel and disable it.**

1. Start Windows without the problem disk. To recognise the channel, it helps to attach another old IDE disk that Windows does start with.
2. Open Device Manager (`devmgmt.msc`) and expand *IDE ATA/ATAPI controllers*. There are several entries named *ATA Channel 0* and *ATA Channel 1*.
3. Open them one by one and look at the *Advanced Settings* tab. The channel of the old IDE port shows a device in **PIO mode**, or no device at all. The channel of your system disk shows **Ultra DMA mode**.
4. In the window of the IDE port's channel, go to the *Driver* tab and click **Disable**. If Windows asks for a restart, decline.
5. Shut the computer down.

**Disable only the channel of the IDE port.** If you disable the channel of the system disk, Windows will not start.

**2. Start with the old disk attached.** Attach the disk with the computer off and switch it on. Windows starts, because it no longer looks at that port.

**3. Enable the port while Windows is running.** In Device Manager, right-click the disabled channel (it has a small down arrow on its icon) and choose **Enable**. Decline a restart. Within a few minutes the disk appears under *Disk drives*.

The port stays the way you leave it. While the disk still holds its old volumes, disable the port again before the next start with that disk attached; if Windows hangs when you try, wait a minute and switch the computer off with its button. Once the disk was completely blank (written with zeros by the full write test, so without a partition table), Windows started normally with the disk attached and the port left enabled. That was tried once; whether deleting the volumes alone (see below) is enough was not tried.

## Delete the volumes on the old disk first

As long as the Conner held an old volume, Windows kept the disk busy from the moment it appeared: the program showed a load of 100 % with no data moving, Disk Management did not open, the quick read test crawled and after 8 % the disk stopped answering.

Once all volumes on the disk were deleted with `diskpart`, the load stayed at 0 % and every test ran calmly. **Deleting the volumes erases what is on the disk**, so do it only when you do not need the data, and be sure you have selected the right disk: in `diskpart`, `list disk` shows the sizes, and the old disk is the one with a few dozen megabytes.

## Running the tests

1. Start `TotalDiskTest-Win7.exe` and select the old disk. The status **Unknown** is expected: the disk has no SMART, so only a surface test says something about it.
2. Run the **read test** first. On a disk this small the quick test checks the whole surface by itself, because it would not be faster than the full test. The Conner took 2 min 45 s.
3. If you do not need the data, run the **write test**, or both tests in sequence. The write of the Conner's 43 MB took about 21 minutes, at about 33 kB/s.

The *Log* tab says what the program did differently. For a disk without LBA addressing it does the following by itself, from version 1.1.1:

- it sends no SMART commands, because such a disk does not know them;
- it reads and writes in requests of 1 kB. With requests of 64 kB every read of the Conner ended after six minutes with an error, although the surface was fine;
- before every write it reads the start of the track it is about to write to, and it repeats a write that the disk refuses. On the Conner about 650 of roughly 42,000 writes had to be repeated, and none failed for good;
- it takes the position of the tracks from the disk's own identification, not from Windows. For a disk that holds no partition table, Windows reports a made-up geometry (255 heads, 63 sectors per track); with it the Conner refused writes about ten times more often and the write test ran at 2 kB/s instead of 33 kB/s. With the disk's own geometry the same blank disk was written in 21 minutes again. The *Log* tab says which geometry was used;
- it shows very low speeds in kB/s.

On other disks of up to 8.4 GB the program first tries a request of the usual size and falls back to 1 kB only when that fails.

## What the results were

| Disk | Read test | Write test |
|---|---|---|
| Conner CP-344, 43 MB, 1989 | Whole surface in 2 min 45 s, no bad or slow block | Whole surface in about 21 min, no bad or slow block; the read after it confirmed the written data. Done three times |
| Maxtor 7080AT, 80 MB, 1991 | Whole surface, no errors | Whole surface, no errors |

The full account, including the attempts that failed and why, is in the table of disks on the page [What has been tested](tested-hardware.md).

## Afterwards

Shut the computer down, disconnect the old disk, and set LBA/Large Mode and SMART for the IDE port back to Auto in the BIOS if you changed them. If you disabled the IDE channel in Device Manager and want to use the port normally again, enable it.
