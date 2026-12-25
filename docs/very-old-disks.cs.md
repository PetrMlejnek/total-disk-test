# Jak otestovat velmi starý disk IDE

[← Zpět na hlavní stránku](../README.cs.md) · [English](very-old-disks.md) · **Česky**

Tato stránka popisuje, jak se programem Total Disk Test podařilo otestovat dva disky z počátků IDE: **Conner CP-344** (43 MB, rok výroby 1989) a **Maxtor 7080AT** (80 MB, rok výroby 1991). Oba jsou starší než SMART a Conner je starší i než adresování LBA. Oba prošly úplným testem zápisu i úplným testem čtení celého povrchu.

Je to záznam toho, co fungovalo na jednom počítači, ne záruka pro každý starý disk. Co ověřeno nebylo, je tak označeno.

## Co bylo použito

- **Počítač s portem IDE na základní desce.** Tady stolní počítač zhruba z roku 2006 (Pentium D) se systémem na disku SSD připojeném přes SATA.
- **32bitové Windows 7** a soubor `TotalDiskTest-Win7.exe`, který běží na čistých Windows 7 bez instalace čehokoli dalšího.
- **Běžný plochý kabel IDE**, propojka na disku nastavená na jediný disk (master).

Takhle starý disk nebyl zkoušen přes adaptér z IDE na USB. U novějších disků IDE se jeden takový adaptér opakovaně odpojoval, takže port IDE na základní desce je jistější cesta.

## Než začnete

- **Disk IDE nikdy nepřipojujte ani neodpojujte za chodu počítače.** Konektor IDE na to na rozdíl od SATA a USB nemá ochranu a disk nebo port se může poškodit.
- **Zkontrolujte pořadí spouštění.** S připojeným starým diskem se z něj počítač může pokusit spustit a zastaví se s hlášením „Missing operating system". Nastavte v BIOSu na první místo systémový disk.
- **Nastavení DMA u portu neměňte.** Na této základní desce BIOS zamrzl pokaždé, když se ta volba měnila s připojeným diskem bez DMA.
- Pro Conner byly v BIOSu u daného portu nastaveny volby LBA/Large Mode a SMART na Disabled. Jestli je to nutné, ověřeno nebylo. Před připojením novějšího disku vraťte obě na Auto.

## Když Windows s připojeným diskem naběhnou normálně

Maxtor 7080AT nic zvláštního nepotřeboval: Windows 7 naběhly, program disk vypsal se stavem Neznámý (disk nemá SMART) a oba úplné testy proběhly. Pokračujte rovnou částí [Spuštění testů](#spuštění-testů).

## Když Windows zůstanou stát u úvodního loga

S připojeným Connerem zůstaly Windows 7 hodinu stát u úvodního loga a kontrolka disku svítila. Windows při startu čekají na každý disk. Řešením je port IDE ve Windows vypnout, spustit počítač s připojeným diskem a port zapnout, až když Windows běží.

**1. Najděte správný kanál IDE a zakažte ho.**

1. Spusťte Windows bez problémového disku. Kanál se snáz pozná, když je připojený jiný starý disk IDE, se kterým Windows naběhnou.
2. Otevřete Správce zařízení (`devmgmt.msc`) a rozbalte *Řadiče IDE ATA/ATAPI*. Je tam několik položek *ATA Channel 0* a *ATA Channel 1*.
3. Otevírejte je postupně a dívejte se na kartu *Upřesnit nastavení*. Kanál starého portu IDE ukazuje zařízení v **režimu PIO**, nebo žádné zařízení. Kanál systémového disku ukazuje **režim Ultra DMA**.
4. V okně kanálu portu IDE přejděte na kartu *Ovladač* a klikněte na **Zakázat**. Kdyby Windows chtěly restart, odmítněte.
5. Vypněte počítač.

**Zakažte jen kanál portu IDE.** Když zakážete kanál systémového disku, Windows nenaběhnou.

**2. Spusťte počítač s připojeným starým diskem.** Disk připojte při vypnutém počítači a zapněte ho. Windows naběhnou, protože se na ten port už nedívají.

**3. Povolte port za běhu Windows.** Ve Správci zařízení klikněte pravým tlačítkem na zakázaný kanál (má na ikoně malou šipku dolů) a zvolte **Povolit**. Restart odmítněte. Během několika minut se disk objeví v části *Diskové jednotky*.

Port zůstane tak, jak ho necháte. Dokud jsou na disku staré svazky, před dalším startem s připojeným diskem port znovu zakažte; kdyby se Windows při tom zasekly, počkejte minutu a vypněte počítač tlačítkem. Když byl disk úplně prázdný (úplným testem zápisu přepsaný nulami, tedy bez tabulky oddílů), Windows s připojeným diskem a povoleným portem naběhly normálně. Vyzkoušeno to bylo jednou; jestli stačí jen smazat svazky (viz níže), vyzkoušeno nebylo.

## Nejdřív smažte svazky na starém disku

Dokud byl na Conneru starý svazek, Windows disk od chvíle, kdy se objevil, nepřetržitě zaměstnávaly: program ukazoval vytížení 100 % bez přenosu dat, Správa disků se neotevřela, rychlý test čtení se vlekl a po 8 % disk přestal odpovídat.

Jakmile byly všechny svazky na disku smazány příkazem `diskpart`, zůstalo vytížení na 0 % a všechny testy proběhly v klidu. **Smazáním svazků přijdete o obsah disku**, proto to dělejte jen tehdy, když data nepotřebujete, a ujistěte se, že máte vybraný správný disk: v `diskpart` ukáže `list disk` velikosti a starý disk je ten s několika desítkami megabajtů.

## Spuštění testů

1. Spusťte `TotalDiskTest-Win7.exe` a vyberte starý disk. Stav **Neznámý** je v pořádku: disk nemá SMART, takže o něm něco řekne jen test povrchu.
2. Nejdřív pusťte **test čtení**. Na takhle malém disku projde rychlý test sám celý povrch, protože by nebyl rychlejší než úplný. Conneru to trvalo 2 min 45 s.
3. Když data nepotřebujete, pusťte **test zápisu**, nebo oba testy po sobě. Zápis 43 MB na Conner trval asi 21 minut při rychlosti asi 33 kB/s.

Na kartě *Protokol* je napsáno, co program udělal jinak. U disku bez adresování LBA dělá od verze 1.1.1 sám tohle:

- neposílá mu příkazy SMART, protože je takový disk nezná;
- čte a zapisuje po požadavcích o velikosti 1 kB. S požadavky o velikosti 64 kB skončilo každé čtení Conneru po šesti minutách chybou, přestože povrch byl v pořádku;
- před každým zápisem přečte začátek stopy, do které se chystá zapisovat, a zápis, který disk odmítne, zopakuje. U Conneru se muselo zopakovat asi 650 ze zhruba 42 000 zápisů a žádný neselhal natrvalo;
- polohu stop si bere z vlastních údajů disku, ne z Windows. U disku, na kterém není tabulka oddílů, hlásí Windows smyšlenou geometrii (255 hlav, 63 sektorů na stopu); Conner s ní odmítal zápisy asi desetkrát častěji a test zápisu běžel rychlostí 2 kB/s místo 33 kB/s. S vlastní geometrií disku se tentýž prázdný disk zapsal zase za 21 minut. Která geometrie se použila, píše karta *Protokol*;
- velmi nízké rychlosti ukazuje v kB/s.

U ostatních disků do 8,4 GB program nejdřív zkusí požadavek obvyklé velikosti a na 1 kB přejde, až když selže.

## Jak to dopadlo

| Disk | Test čtení | Test zápisu |
|---|---|---|
| Conner CP-344, 43 MB, 1989 | Celý povrch za 2 min 45 s, žádný chybný ani pomalý blok | Celý povrch asi za 21 min, žádný chybný ani pomalý blok; čtení po něm potvrdilo zapsaná data. Provedeno třikrát |
| Maxtor 7080AT, 80 MB, 1991 | Celý povrch, bez chyb | Celý povrch, bez chyb |

Celý průběh včetně pokusů, které nevyšly, a proč, je v tabulce disků na stránce [Co je ověřeno](tested-hardware.cs.md).

## Potom

Vypněte počítač, starý disk odpojte a v BIOSu vraťte volby LBA/Large Mode a SMART u portu IDE na Auto, pokud jste je měnili. Jestli jste ve Správci zařízení zakázali kanál IDE a chcete port zase běžně používat, povolte ho.
