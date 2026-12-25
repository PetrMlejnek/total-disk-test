# Surface tests in detail

[← Back to the main page](../README.md) · **English** · [Česky](surface-tests.cs.md)

| | Quick test | Full test |
|---|---|---|
| What it checks | 2,500 samples spread evenly over the whole disk | Every sector |
| How long it takes | Seconds to minutes | Hours |
| When to use it | First look: a badly damaged disk shows up at once | Before you trust the disk with data |

Either scope can run as a **read test**, a **write test**, or **both in sequence**. A test can be stopped at any time; on a failing disk the stop takes effect when the request in progress returns, which can take a while.

The order of both tests in sequence depends on the disk:

- **Hard disk: write first, then read.** After the write every place holds data, so the read test that follows really reads the whole surface. This takes as long as the two tests on their own.
- **SSD: read first, then write.** On an SSD the write test reads the data back and compares it by itself, and it ends by releasing the disk with TRIM, after which there would be nothing left to read.
- **Flash drive or memory card: read first, then write**, for the same reason: the write test reads the data back and compares it by itself.

Progress is drawn as a map of 2,500 blocks:

| Colour | Meaning |
|---|---|
| Green | Read or written without a problem |
| Orange | Worked, but slowly (one piece of up to 1 MB took more than 500 ms; slow media are judged by their own pace, see below) |
| Red | Error |
| Blue | Being tested now |
| Grey | Not tested yet |

In a large window every square of the map is one block. Where there is less room, on a small monitor for example, one square stands for several neighbouring blocks and shows the worst of them, so the squares stay easy to see; pointing at a square shows which blocks it covers.

Under the map is a chart of the speed along the disk, from its start to its end.

Flash drives, memory cards and disks on a USB 1.x connection are slow by nature, and a fixed limit of 500 ms would paint them orange from end to end. On them a piece counts as slow only when it takes several times longer than is usual for that medium in the same test: four times the usual time when reading and eight times when writing, and never less than 500 ms when reading or 2 s when writing.

## Is the test as fast as the disk can go?

A slow test does not have to mean a failing disk. Often something outside the disk holds it back, and the program tries to say what.

Before a **full write test on a hard disk** the program spends a second or two measuring how fast the disk reads at five places, from its start to its end. A healthy hard disk writes about as fast as it reads, so this is the measure for the write test:

| Speed figure | Meaning |
|---|---|
| Green | Writing runs at half the read speed in the same place or more |
| Orange | Writing runs at less than half the read speed in the same place, or the program knows of something that holds the test back |
| Not highlighted | There is nothing to compare with and nothing known holds the test back |

A line under the test status names the reason. The program knows these three:

- **The write cache of the disk is turned off.** The disk then writes several times slower than it reads. It is a setting in Windows, not a fault.
- **A slow USB port.** USB 2.0 carries only around 40 MB/s (30 to 45 MB/s, depending on the adapter). It is named only when the test runs near that speed; an old disk that is slower than the port by itself is not held back by it.
- **Another disk in the same enclosure is working at the same time.** Two disks in one dock share one chip and slow each other down.

When writing is slow and the program knows no reason, it lists the possible ones: a shingled (SMR) disk, which slows down during long writes, or another program working with the disk.

In the chart under the map the read speed measured for comparison is drawn as a dashed line and the parts where the test ran slower than the disk can go are orange. When the test ends, the log says how fast writing was compared with reading on average.

Read tests, quick tests and SSDs are not compared this way, so there the speed is highlighted only for the reasons the program knows for certain (in a quick write test that includes a write cache that is turned off). An SSD often writes more slowly than it reads and that is normal. A quick test jumps between samples and the disk spends most of the time moving its heads, so even a healthy disk writes several times slower in it than it reads in one piece. Orange here never means an error on the disk: errors stay red. The limit of one half is an estimate and may be adjusted as more disks are tested.

## When the disk is clearly failing

A failing disk can take many seconds to answer a single request, so a test that waits for every piece would run for hours. The program does not make you wait for a result that is already clear:

- The quick read test skips the rest of a sample as soon as one piece of it is slow or unreadable.
- A quick test **ends by itself** when at least half of the blocks tested so far (and at least 20 of them) are slow or bad, or when 50 blocks are bad. The result then says that the disk is faulty or badly connected.
- A full test keeps running, because you asked for the whole surface, but it tells you that the result is already clear and that you can stop it.
- When both tests run in sequence and the first one ends early, the second one is not started.

Before and after each test the program also notes the SMART error counters (reallocated, pending and uncorrectable sectors, uncorrectable errors, NVMe data integrity errors). If any of them rose during the test, the result says so.

## When the disk disconnects during a test

A disk on a USB cable, in an enclosure or in a dock can drop out for a moment and come back: a loose cable, a weak power supply, or trouble with another disk in the same enclosure. The test does not end at that point:

- It waits up to 60 seconds for the disk to return. The status line counts the seconds down, and the log records where the disk dropped out.
- When the disk is back, the program makes sure that it is the same disk. Its model, serial number, size and connection have to match, and so does a piece of data the test remembers from it (data read before the dropout, or data the write test had already written). Windows may give the returned disk a different number; the program follows it. If the program cannot be sure, the test ends. A write test never continues on a disk it cannot identify, and it does not continue at all on a disk that reports no serial number.
- The place where the disk dropped out is tried once more. If it passes, the test goes on. If the disk drops out again at the same place, the place is marked as bad and the test moves on.
- If the disk does not come back within 60 seconds, or drops out more than 10 times in one test, the test ends and says where.

A test during which the disk disconnected never counts as clean, even when every place passed in the end. The result says how many times the disk dropped out and where. The cause may be the disk, but just as well its connection, so repeat the test with another cable, enclosure or port.

## Retesting slow and bad blocks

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

The program remembers the places (up to 5,000 per test) only while the disk stays selected. They are forgotten when you select another disk or close the program. Reloading the list of disks keeps them as long as the same disk is still there.

## Read test

Reads the data and reports places that cannot be read or that respond slowly. It changes nothing on the disk and also works on the disk Windows runs from.

## Write test

**After a write test the data on the disk is lost.** Even the quick write test, which overwrites only samples, removes all partitions and the file system. It is not a secure erase, though: after a quick test most of the old data is still physically on the disk, and recovery tools can find it.

- On a hard disk it writes zeros. It does not read them back; run both tests in sequence to have the written disk read as well.
- On an SSD it writes random data, then reads the data back and compares it, and finally releases the whole disk with the TRIM command. A full write uses up one of the several hundred to several thousand rewrite cycles an SSD can take.
- On a flash drive or memory card it writes random data and, once everything is written, reads it back and compares it. TRIM is not used. This also reveals a counterfeit that reports more capacity than it has: it accepts every write without an error and loses the data silently. The result then says that the capacity is false and estimates the real one. Only the full test proves the capacity; the quick test checks samples.
- After the test the disk is empty. Initialize and format it in Windows Disk Management before using it again.

Safeguards:

- The write test is not offered for the disk that holds Windows, for the disk the computer starts from (the one with the EFI or System Reserved partition, which can be a different disk) or for the disk the program runs from.
- Before it starts, a dialog shows the disk's model, capacity, serial number and the volumes found on it at that moment, and you have to tick a box confirming that the data will be erased.
- After you confirm, and once more right before the partitions are removed, the program checks that the disk is still the same disk in the same place. If a disk was unplugged or swapped while the dialog was open, nothing is written.

