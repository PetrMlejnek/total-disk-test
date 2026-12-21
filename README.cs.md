# Total Disk Test

Malý nástroj pro Windows, který srozumitelně řekne, jestli je pevný disk nebo SSD ještě v pořádku a dá se na něj spolehnout.

[English](README.md) · **Česky**

![Total Disk Test se selhávajícím pevným diskem: stav Špatný a úplný test čtení s chybnými a pomalými bloky](docs/screenshot-failing-hdd.png)

*Selhávající pevný disk: jeho vlastní údaje o stavu říkají Špatný a úplný test čtení našel nečitelné bloky (červené) a pomalé bloky (oranžové). Snímek je z anglického rozhraní, program umí i češtinu. Ukazuje vymyšlená ukázková data, ne skutečný disk.*

Total Disk Test čte údaje o stavu, které si disk vede sám (SMART), sleduje jeho teplotu a vytížení a testuje povrch čtením nebo zápisem. Je to jeden malý program, nic se neinstaluje. Rozhraní je česky a anglicky.

> **Test zápisu smaže disk.** Čtení je vždy bezpečné. Test zápisu zruší všechny oddíly a přepíše data, proto ho pouštějte jen na disk, jehož obsah už nepotřebujete. Podrobnosti jsou v části [Test zápisu](#test-zápisu).

## Co ukazuje

- **Stav disku**: Dobrý, Pozor nebo Špatný, vyhodnocený z dat SMART. Funguje s disky SATA, USB i NVMe.
- **Teplota**: aktuální hodnota a průběžně aktualizovaný graf, takže vidíte, jak se disk během testu zahřívá.
- **Vytížení disku**: graf s procenty a rychlostí čtení a zápisu, podobně jako ve Správci úloh.
- **Počet zapnutí** a **hodiny provozu**.
- **Zbývající životnost SSD** a **celkem zapsaná data** (jen u SSD).
- **Všechny atributy SMART** s hodnotami, prahy a stavem každého z nich; stav má zelený, oranžový nebo červený čtvereček, takže je problém vidět na první pohled.
- **Upozornění na pomalý port USB**: když je disk připojen přes USB 2.0, program to oznámí a doporučí rychlejší port, protože test by trval zbytečně dlouho.

![Total Disk Test s opotřebeným SSD: stav Špatný, zbývají 3 % životnosti a rychlý test čtení s chybnými a pomalými bloky](docs/screenshot-failing-ssd.png)

*Opotřebené SSD, kterému zbývají 3 % životnosti, po rychlém testu čtení. I tento snímek ukazuje vymyšlená ukázková data.*

## Testy povrchu

| | Rychlý test | Úplný test |
|---|---|---|
| Co kontroluje | 2 500 vzorků rozložených rovnoměrně po celém disku | Každý sektor |
| Jak dlouho trvá | Sekundy až minuty | Hodiny |
| Kdy ho použít | První pohled: hodně poškozený disk se ukáže hned | Než disku svěříte data |

Oba rozsahy lze spustit jako **test čtení**, **test zápisu**, nebo **oba testy po sobě**. Test jde kdykoli zastavit.

Pořadí obou testů po sobě záleží na disku:

- **Pevný disk: nejdřív zápis, pak čtení.** Po zápisu jsou data na všech místech, takže navazující test čtení opravdu přečte celý povrch. Trvá to stejně dlouho jako oba testy zvlášť.
- **SSD: nejdřív čtení, pak zápis.** Na SSD test zápisu zapsaná data sám přečte a porovná a nakonec disk uvolní příkazem TRIM, takže by po něm už nebylo co číst.

Průběh se kreslí jako mapa 2 500 bloků:

| Barva | Význam |
|---|---|
| Zelená | Přečteno nebo zapsáno bez problému |
| Oranžová | Povedlo se, ale pomalu (jeden kus dat do 1 MB trval déle než 500 ms) |
| Červená | Chyba |
| Modrá | Právě se testuje |
| Šedá | Zatím netestováno |

Pod mapou je graf rychlosti podél disku, od začátku po konec.

### Když je disk zjevně vadný

Vadnému disku může odpověď na jediný požadavek trvat mnoho sekund, takže test, který by čekal na každý úsek, by běžel hodiny. Program vás nenechá čekat na výsledek, který už je jasný:

- Rychlý test čtení přeskočí zbytek vzorku, jakmile je některý jeho úsek pomalý nebo nečitelný.
- Rychlý test **skončí sám**, když je pomalá nebo chybná aspoň polovina dosud prošlých bloků (a nejméně 20 z nich), nebo když je 50 bloků chybných. Výsledek pak říká, že disk je vadný, nebo špatně připojený.
- Úplný test běží dál, protože jste chtěli celý povrch, ale upozorní, že výsledek už je jasný a test můžete zastavit.
- Když běží oba testy po sobě a první skončí předčasně, druhý se nespustí.

Před každým testem a po něm si program také poznamená počitadla chyb ze SMART (přemapované, čekající a neopravitelné sektory, neopravitelné chyby, u NVMe chyby integrity dat). Pokud se některé během testu zvýšilo, výsledek to uvede.

### Když se disk během testu odpojí

Disk na kabelu USB, v rámečku nebo v dokovací stanici může na chvíli vypadnout a zase se vrátit: uvolněný kabel, slabé napájení, nebo potíže jiného disku ve stejném rámečku. Test v tu chvíli neskončí:

- Čeká na návrat disku nejdéle 60 sekund. Na stavovém řádku je vidět odpočet a do protokolu se zapíše místo, kde disk vypadl.
- Když se disk vrátí, program si ověří, že je to tentýž disk. Musí souhlasit model, sériové číslo, velikost a připojení a také kousek dat, který si test z disku pamatuje (data přečtená před výpadkem, nebo data, která už test zápisu zapsal). Windows mohou vrácenému disku dát jiné číslo; program ho následuje. Když si program jistý být nemůže, test skončí. Test zápisu nikdy nepokračuje na disku, který nedokáže určit, a na disku, který nehlásí sériové číslo, nepokračuje vůbec.
- Místo, na kterém disk vypadl, se zkusí ještě jednou. Když projde, test pokračuje dál. Když disk na stejném místě vypadne znovu, místo se označí jako chybné a test jde dál.
- Když se disk do 60 sekund nevrátí, nebo během jednoho testu vypadne víc než 10krát, test skončí a uvede, na kterém místě.

Test, při kterém se disk odpojil, se nikdy nepočítá jako bezchybný, ani když nakonec všechna místa prošla. Výsledek uvádí, kolikrát disk vypadl a kde. Příčinou může být disk, ale stejně dobře jeho připojení, proto test zopakujte s jiným kabelem, rámečkem nebo portem.

### Opakování pomalých a chybných bloků

Když test skončí s několika pomalými nebo chybnými bloky, nemusíte ho pouštět celý znovu. Tlačítko **Zopakovat pomalé a chybné bloky** zopakuje test jen na místech, která dokončený test označil. Číslo na tlačítku říká, kolik jich je.

- Patří k testu, který je vidět v mapě (**Zobrazit mapu: čtení / zápisu**, pod mapou), a je to stejný druh testu: po testu čtení čte, po testu zápisu zapisuje. Opakovaný zápis žádá stejné potvrzení jako test zápisu a stejně jako on zruší všechny oddíly.
- Každé místo se zkusí třikrát a počítá se nejhorší výsledek. Místo, které selže, se dál nezkouší: čekání na nečitelný sektor trvá dlouho a výsledek už je jasný. Na SSD každý pokus zapíše jinak označená data, přečte je zpět a porovná.
- Mapa si ponechá zbytek původního testu a překreslí jen opakované bloky. Ve zprávě je původní test i opakování.
- Když jsou některá místa pomalá nebo chybná znovu, tlačítko zůstane k dispozici pro další kolo.

| Výsledek opakování | Co znamená |
|---|---|
| Všechna místa prošla a první test je našel jen jako pomalá | Nejspíš šlo o chvilkové zdržení (disk nebo počítač měl práci), ne o vadné místo. |
| Znovu pomalé na stejném místě | Disk tam má nejspíš slabé místo. Sledujte SMART a mějte zálohu. |
| Znovu chybné | Disk není spolehlivý. |
| Teď prošlo, ale první test tam hlásil chybu | Místo, které jednou selže a jindy projde, je nestabilní. Na disk se nespoléhejte. |

Program si místa pamatuje (nejvýš 5 000 na jeden test) jen po dobu, kdy zůstává vybraný stejný disk. Zapomene je, když vyberete jiný disk, načtete seznam disků znovu nebo program zavřete.

### Test čtení

Čte data a hlásí místa, která nejdou přečíst nebo odpovídají pomalu. Na disku nic nemění a funguje i na disku, ze kterého běží Windows.

### Test zápisu

**Test zápisu zničí všechna data na disku.** I rychlý test zápisu, který přepisuje jen vzorky, zruší všechny oddíly a souborový systém.

- Na pevný disk zapisuje nuly. Zpětně je nečte; aby se zapsaný disk i přečetl, pusťte oba testy po sobě.
- Na SSD zapisuje náhodná data, pak je přečte zpět a porovná a nakonec celý disk uvolní příkazem TRIM. Úplný zápis spotřebuje jeden přepisovací cyklus SSD z několika set až tisíců, které disk vydrží.
- Po testu je disk prázdný. Před dalším použitím ho inicializujte a naformátujte ve Správě disků.

Pojistky:

- Test zápisu se nenabízí pro disk, na kterém jsou Windows, ani pro disk, ze kterého program běží.
- Před spuštěním se zobrazí okno s modelem, kapacitou, sériovým číslem a svazky disku a musíte zaškrtnout, že rozumíte smazání dat.

## Stažení a spuštění

1. Stáhněte `TotalDiskTest.exe` ze stránky [Releases](https://github.com/PetrMlejnek/total-disk-test/releases). Program si můžete také sestavit sami, viz [Sestavení ze zdrojového kódu](#sestavení-ze-zdrojového-kódu).
2. Spusťte ho. Program není digitálně podepsaný, takže Windows mohou při prvním spuštění staženého souboru zobrazit upozornění „Systém Windows ochránil váš počítač": zvolte **Další informace** a pak **Přesto spustit**. Chcete-li mít jistotu, že jde o zveřejněný soubor, porovnejte jeho kontrolní součet SHA-256 s tím, který je uveden v poznámkách k vydání. Windows se pak zeptají na oprávnění správce, která program potřebuje ke čtení dat SMART a k přímému přístupu na disk. Když je odmítnete, program se spustí, ale nemůže pouštět testy povrchu a u většiny disků ani číst data SMART.
3. Nahoře vyberte disk.

Na spodním řádku okna je vidět verze programu a autor. Odkaz **Aktualizace ke stažení** tam otevře v prohlížeči stránku Releases. Aktualizaci provedete tak, že stáhnete novější `TotalDiskTest.exe` a starý soubor jím nahradíte; nastavení jazyka zůstane. Program sám se k internetu nikdy nepřipojuje. Verze je také uvedena na začátku každé uložené zprávy.

Požadavky: 64bitové Windows 10 nebo 11. Program používá .NET Framework 4.x, který je součástí Windows, takže se nic neinstaluje.

## Jak disk zkontrolovat

1. Vyberte disk a podívejte se na **Stav disku**. Špatný znamená, že disk nemáte používat na nic, na čem vám záleží.
2. Spusťte **rychlý test čtení**. Červené bloky nebo hodně oranžových znamenají poškozený disk. Když test skončí sám předčasně, je disk vadný, nebo špatně připojený: zkuste jednou jiný kabel, rámeček nebo port, a pokud je výsledek stejný, disk přestaňte používat.
3. Když je rychlý test čistý a chcete mít jistotu, spusťte **úplný test čtení**.
4. U prázdného disku, nebo disku, který stejně budete mazat, jsou nejdůkladnější kontrolou **oba testy po sobě**: pevný disk se celý zapíše a pak přečte, u SSD se zapsaná data přečtou zpět a porovnají.
5. Když test skončí jen s několika pomalými nebo chybnými bloky, zjistěte tlačítkem **Zopakovat pomalé a chybné bloky**, jestli se opakují.

**Testujte vždy jen jeden disk**, hlavně když některý z disků může být vadný. Vadný disk, který se zasekne na nečitelném místě, dokáže na několik sekund zdržet i ostatní disky ve stejném rámečku nebo dokovací stanici a někdy i disky na stejném řadiči USB. Zdravý disk testovaný vedle něj pak ukazuje pomalé bloky nebo se odpojuje a jeho výsledek vypovídá spíš o sousedovi než o něm samotném. Pokud se to mohlo stát, otestujte disk znovu samostatně.

**Uložit zprávu…** zapíše textovou zprávu s údaji o disku, atributy SMART a výsledky testů.

## Jak číst výsledek

**Stav disku**

- **Dobrý**: SMART nehlásí žádný problém. Na řádku pod stavem přesto může být poznámka, viz neopravitelné chyby níže.
- **Pozor**: disk ještě funguje, ale jeví známky opotřebení nebo poškození. Příklady: přemístěné nebo čekající sektory na pevném disku, SSD se zbývající životností 10 % nebo méně, opakované nebo přibývající neopravitelné chyby. Zálohujte data a počítejte s výměnou.
- **Špatný**: kritický atribut dosáhl meze stanovené výrobcem, SSD zbývá 5 % životnosti nebo méně, nebo disk NVMe hlásí kritické varování. Na disk se přestaňte spoléhat.
- **Neznámý**: disk nebo jeho adaptér USB data SMART neposkytuje.

**Neopravitelné chyby**

Disk si počítá, kolikrát za celou dobu provozu nedokázal data přečíst správně. Disky SATA to číslo hlásí jako neopravitelné chyby (atribut SMART BB), disky NVMe jako chyby integrity dat. Počitadlo se nikdy nenuluje, takže jedna chyba může být roky stará. Žádná norma pro něj mez neurčuje, proto má program vlastní pravidlo:

- Méně než 10 chyb: stav zůstává **Dobrý** a číslo je pod ním uvedené jako „Ojedinělé neopravitelné chyby“, u disku NVMe jako „Ojedinělé chyby integrity dat“. Vysvětlení se zobrazí po najetí myší na stav. Mějte zálohu a spusťte úplný test čtení.
- 10 chyb a více: **Pozor**.
- Číslo, které roste, zatímco program disk sleduje: **Pozor** bez ohledu na počet. Také test ohlásí, pokud se počitadlo během něj zvýšilo.

Program si číslo mezi spuštěními nepamatuje. Jestli roste v řádu týdnů, zjistíte tak, že si teď uložíte zprávu a porovnáte ji s pozdější.

Něco jiného jsou sektory, které pevný disk nedokáže přečíst právě teď: čekající a neopravitelné sektory znamenají **Pozor** už od prvního.

**Co je dobré vědět**

- Čistý rychlý test prošel jen vzorky. Než disku začnete věřit, pusťte úplný test.
- U SSD test čtení doopravdy prověří jen místa, kde jsou data. Na prázdná místa odpovídá řadič disku, aniž by paměťové buňky četl. Celé SSD prověří test zápisu, který přečtená data porovnává se zapsanými.
- Totéž platí pro pevné disky, které podporují příkaz TRIM, což umí řada novějších disků se šindelovým zápisem (SMR). Na prázdná místa odpoví, aniž by četly plotny, takže test čtení může běžet rychleji, než disk doopravdy číst dokáže, a mnoho neprokáže. U disku, který můžete smazat, to řeší oba testy po sobě: když jsou na všech místech data, test čtení je opravdu přečte.
- Program řekne, když se to stalo. Test čtení si poznamená místa, která vrátila samé nuly. U pevného disku pak změří, jak rychle na nich disk odpovídá: skutečné čtení znamená přestavit hlavy a počkat na otočení ploten, což trvá několik milisekund, takže odpověď za zlomek té doby z ploten nepochází. U SSD se nic takového změřit nedá, proto se program řídí tím, jestli disk umí TRIM. Výsledek pak uvede, jakou část disku taková prázdná místa tvořila. U pevného disku je výsledkem varování místo „dokončen bez chyb“, když je to většina disku. SSD pro volné místo žádné paměťové buňky nedrží, takže tam není co číst a uložená data se přečetla všechna; u SSD je proto výsledkem varování jen tehdy, když je prázdný celý disk a test tedy neprověřil nic. V mapě tyto bloky zůstávají zobrazené jako v pořádku.
- Žádný test nezaručí, že disk zítra neselže. Zálohujte.

## Jazyk

Přepínač jazyka je vpravo nahoře. Při prvním spuštění se program řídí jazykem Windows: čeština pro češtinu a slovenštinu, jinak angličtina. Volba se ukládá do `%APPDATA%\TotalDiskTest\settings.ini`.

## Příkazová řádka

| Parametr | Co dělá |
|---|---|
| `--report <soubor>` | Zapíše do souboru textový přehled všech disků a skončí, aniž by otevřel okno. |
| `--lang en` nebo `--lang cs` | Použije pro toto spuštění daný jazyk. |

Další parametry slouží k vývoji a zkoušení. Jsou popsány v [CONTRIBUTING.md](CONTRIBUTING.md) (anglicky).

## Sestavení ze zdrojového kódu

Nejsou potřeba žádné vývojové nástroje. Sestavení používá kompilátor C#, který je součástí Windows.

```
build.cmd
```

Vedle skriptu vznikne `TotalDiskTest.exe`.

## Stav projektu

Verze 1.0.0 je první vydaná verze. Co je zatím ověřeno a co ne:

| Oblast | Stav |
|---|---|
| SMART, teplota a vytížení u pevných disků a SSD připojených přes SATA, NVMe a USB 3 | Ověřeno na skutečných discích uvedených níže |
| Rychlý test čtení na SSD NVMe a na pevném disku | Ověřeno na skutečných discích |
| Předčasné ukončení rychlého testu čtení na vadném disku | Ověřeno na skutečném opotřebovaném SSD SATA: test skončil sám asi po minutě, jinak by běžel hodiny |
| Předčasné ukončení rychlého testu zápisu, upozornění během úplného testu, hlášení počitadel SMART, která se během testu zvýšila | Ověřeno na zkušebním souboru a na vymyšlených datech, ne na skutečném vadném disku |
| Rychlý test zápisu na pevném disku | Ověřeno na skutečném disku |
| Test zápisu s ověřením zpětným čtením (režim SSD) | Ověřeno na zkušebním souboru, včetně odhalení záměrně poškozených dat |
| Rychlý test zápisu na skutečném SSD s ověřením zpětným čtením a příkazem TRIM | Ověřeno na skutečném SSD SATA: 31,5 GB zapsáno a porovnáno bez neshody. Disk příkaz TRIM přijal; že bloky skutečně uvolnil, se zvlášť neověřovalo. |
| Úplný test zápisu na skutečném SSD | Ověřeno na skutečném SSD SATA 256 GB v rámečku USB 3: celý povrch se zapsal a porovnal za 2 h 54 min bez neshody a bez chybného bloku. 3 bloky odpověděly pomalu a výsledek to uvedl. Ten běh probíhal na stejném počítači současně s testem vadného pevného disku. Druhý úplný test zápisu téhož SSD, při kterém vadný disk nepracoval, skončil bez chybného i pomalého bloku, takže pomalé bloky nejspíš způsobil vadný disk, viz [Testujte vždy jen jeden disk](#jak-disk-zkontrolovat). U druhého SSD (Intel 520, 60 GB), testovaného ve chvíli, kdy se na stejném počítači četl jiný disk, ohlásil úplný test zápisu jeden chybný blok. Údaje SMART disku potom žádnou chybu neukazovaly a opakování toho bloku i rychlý test prošly, chyba se tedy neopakovala. Její příčina není známa. |
| Úplný test čtení přes celý skutečný disk | Ověřeno na skutečném pevném disku 160 GB a na dvou skutečných SSD SATA (256 GB a 60 GB). Také na dvou skutečných SSD NVMe (500 GB a 4 TB), bez chybného i pomalého bloku; 30 % a 77 % toho, co vrátily, byla prázdná místa, což výsledek uvádí. Na skutečném pevném disku 1 TB (WD10SPZX) test doběhl bez chyby, ale rychleji, než disk dokáže číst z ploten, takže povrch neprověřil, viz poznámka níže. |
| Úplný test zápisu přes celý skutečný disk | Ověřeno na skutečném pevném disku 160 GB: celý povrch se zapsal za 1 h 42 min bez chyby (režim pevného disku, tedy bez ověření zpětným čtením). Také na skutečném pevném disku 1 TB: 3 h 5 min, bez chyby. A na skutečném pevném disku 500 GB: 1 h 32 min, bez chyby. |
| Životnost a zapsaná data u SSD SATA (význam těchto atributů se u výrobců liší) | Ověřeno na dvou skutečných SSD SATA (Kingston a Samsung určený výrobcům počítačů, který oba údaje hlásí jinak než běžně prodávané disky Samsung). U třetího (2-Power) se životnost určuje nepřímo a jednotka zapsaných dat byla změřena úplným testem zápisu, viz níže. U čtvrtého (Intel 520) se životnost, zapsaná data i hodiny provozu shodují s programem CrystalDiskInfo a jednotka zapsaných dat byla změřena při testu zápisu, viz níže. Ostatní výrobci jen na vymyšlených datech |
| Pokračování testu poté, co se disk odpojí a vrátí | Ověřeno jen na simulovaném odpojení: na zkušebních souborech (test čtení, test zápisu, test zápisu s ověřením zpětným čtením, disk, který se nevrátí, disk, který se vrátí s jiným obsahem) a v rychlém testu čtení dvou skutečných vnitřních disků (SSD NVMe a pevný disk SATA), kde se opětovné nalezení disku a kontrola jeho obsahu prováděly na skutečném hardwaru. Skutečné odpojení disku na USB s touto verzí zatím vidět nebylo. |
| Oba testy po sobě na pevném disku v pořadí zápis, pak čtení | Ověřeno na skutečném pevném disku 500 GB (WD5000LPCX) v rámečku USB 3: zápis trval 1 h 32 min a čtení po něm 1 h 31 min, obojí bez chybného bloku, a počitadla chyb SMART se nezměnila. Čtení běželo rychlostí ploten (92 MB/s). Jeden blok při čtení odpověděl pomalu, v době, kdy na témže počítači běžel test čtení jiného disku; opakovaný test ten blok přečetl třikrát bez zpoždění. |
| Test čtení: rozpoznání prázdných míst, na která disk odpoví bez čtení | Ověřeno na zkušebních souborech se simulovanou odezvou. Na skutečných discích byly vidět jen případy, kdy není co hlásit: tři pevné disky bez TRIM, jeden z nich se šindelovým zápisem, odpovídaly za 15 až 23 ms na místech s daty i na místech se samými nulami a program správně uvedl, že je disk opravdu četl. Totéž na pevném disku, který test zápisu právě zaplnil nulami: vracel samé nuly, odpovídal za 20 ms a program uvedl, že je disk opravdu četl. Na dvou SSD NVMe tvořily nuly 30 % a 77 % vzorků a program je uvedl jako neprověřené, což je u SSD předpoklad. Oba výsledky se ukazují jako dokončené bez chyb s poznámkou; varování zůstává pro SSD, které je prázdné celé, a to bylo vyzkoušeno jen na zkušebním souboru. Případ, kvůli kterému to vzniklo, tedy pevný disk s TRIM a prázdnými místy, s tím vyzkoušen nebyl. |
| Opakování pomalých a chybných bloků | Ověřeno na zkušebních souborech se simulovanými pomalými a chybnými místy: test čtení, test zápisu, test zápisu s ověřením čtením, opakování zastavené v půlce, odpojení disku během opakování, opakování opakování. Na skutečných discích vyzkoušeno třikrát: úplný test čtení skutečného SSD SATA (Intel 520) ohlásil 17 pomalých bloků a opakování přečetlo každý z nich třikrát bez zpoždění. Když úplný test zápisu téhož disku ohlásil jeden chybný blok, prošlo i opakování toho bloku. Na skutečném pevném disku (WD5000LPCX) ohlásil úplný test čtení jeden pomalý blok a opakování ho přečetlo třikrát bez zpoždění. Opakování, při kterém blok selže znovu, na skutečném disku zatím vidět nebylo. |
| Odkazy na spodním řádku okna (aktualizace, web projektu, podpora autora) | Ověřen vzhled. Otevření v prohlížeči zatím vyzkoušeno není. |
| Upozornění na USB 2.0 na skutečném pomalém portu | Zatím neověřeno, jen simulováno |
| Windows 10, měřítko zobrazení jiné než 100 % | Zatím neověřeno |

### Druhy disků, které program už viděl

Disky se liší tím, jak ukládají data, jak hlásí svůj stav a jak jsou připojené, a každý takový rozdíl je místo, kde se program jako tento může splést. Tabulky říkají, se kterými druhy se program setkal na skutečném hardwaru. **Ano** znamená, že to hlavní bylo vyzkoušeno na skutečném disku toho druhu, **Zčásti**, že něco důležitého ještě chybí, **Ne**, že žádný takový disk vyzkoušen nebyl. Jednotlivé disky jsou vyjmenované v další části.

**Pevné disky**

| Druh disku | Vyzkoušeno | Na čem | Co ještě chybí |
|---|---|---|---|
| Stolní disk 3,5" s běžným zápisem (CMR) | Ano | Seagate ST3160212AS: rychlý i úplný test čtení a zápisu. Toshiba HDWD130 a Seagate ST3000DM001: údaje SMART a rychlý test čtení | |
| Notebookový disk 2,5" | Ano | WD5000LPCX: údaje SMART, úplný test zápisu a po něm úplný test čtení rychlostí ploten. WD10SPZX: údaje SMART, úplný test zápisu | |
| Šindelový zápis (SMR) bez TRIM | Zčásti | Seagate ST6000DM003: údaje SMART a rychlý test čtení | Úplné testy, testy zápisu |
| Šindelový zápis (SMR) s TRIM | Zčásti | WD10SPZX: údaje SMART, úplný test zápisu a úplný test čtení, na který disk z větší části odpověděl bez čtení | Varování o prázdných místech na skutečném disku |
| Velký disk nad 2 TB | Zčásti | Disky 3 TB, 6 TB a 8 TB: údaje SMART. Disk 8 TB: úplný test čtení, který doběhl do konce | Úplný test zápisu |
| Disk s vadnými sektory | Zčásti | WD5000AAKX s čekajícími a neopravitelnými sektory: stav Pozor, pomalé bloky při testu čtení | Test čtení takového disku, který doběhne do konce, a test zápisu |
| Starší disk s konektorem IDE (PATA), přes adaptér USB | Ne | | Všechno. Takové disky jsou starší než některé údaje, které program čte: nemusí hlásit otáčky ani teplotu a některé počítají dobu provozu v jiných jednotkách než hodinách |
| Hybridní disk (SSHD), disk plněný heliem, disk s logickými sektory 4096 bajtů (4Kn) | Ne | | Všechno |

Vyzkoušeny byly pevné disky značek Seagate, Western Digital a Toshiba. Jiné značky, například HGST, Hitachi a Samsung, zatím ne.

**SSD**

| Druh disku | Vyzkoušeno | Na čem | Co ještě chybí |
|---|---|---|---|
| SSD SATA | Ano | Samsung (model pro výrobce počítačů), Kingston, Intel 520 a 2-Power: údaje SMART a zbývající životnost. Na dvou z nich úplný test čtení i zápisu | Zbývající životnost a zapsaná data u dalších značek (Crucial a Micron, WD a SanDisk, Samsung z běžného prodeje, ADATA a další) jsou ověřené jen proti vymyšleným datům |
| SSD NVMe | Zčásti | Samsung 990 PRO a 970 EVO: údaje SMART, zbývající životnost, rychlý i úplný test čtení | Testy zápisu, disk jiné značky |
| Opotřebované SSD | Ano | Kingston SUV400: stav a předčasné ukončení rychlého testu čtení | |

**Připojení**

| Připojení | Vyzkoušeno | Na čem | Co ještě chybí |
|---|---|---|---|
| Vnitřní port SATA | Zčásti | Tři pevné disky: údaje SMART a rychlý test čtení | Úplné testy a testy zápisu (na těch discích jsou data), SSD SATA |
| Vnitřní slot NVMe | Zčásti | Dvě SSD, viz SSD NVMe výše | Viz SSD NVMe výše |
| Rámeček nebo dokovací stanice USB 3 s diskem SATA | Ano | Jedna dokovací stanice a jeden rámeček se stejným čipem můstku: všechny testy | Jiné čipy můstků. Některé údaje SMART nepředávají a stav je pak Neznámý |
| Rámeček USB s SSD NVMe | Ne | | Všechno. Údaje SMART tam nemusí být dostupné: program o ně žádá Windows a nepoužívá příkazy jednotlivých výrobců můstků |
| Port USB 2.0 | Ne | | Upozornění na pomalé připojení bylo zatím jen simulované |
| Flash disk USB, paměťová karta | Ne | | Všechno. Taková média údaje SMART nemají; testy povrchu by fungovat měly |
| Disk SAS, disk za řadičem RAID, Prostory úložišť | Ne | | Všechno. Program čte údaje SMART jen z disků SATA a NVMe |

### Disky, na kterých byl program vyzkoušen

| Disk | Připojení | Co se ověřilo |
|---|---|---|
| Toshiba HDWD130 (pevný disk 3 TB) | SATA | Údaje SMART, teplota, počet zapnutí a hodiny provozu; rychlý test čtení |
| Seagate ST6000DM003 (pevný disk 6 TB, šindelový zápis) | SATA | Údaje SMART, teplota, počet zapnutí a hodiny provozu; rychlý test čtení |
| Seagate ST3000DM001 (pevný disk 3 TB) | SATA | Údaje SMART, teplota, počet zapnutí a hodiny provozu; stav Pozor kvůli více než tisíci hlášeným neopravitelným chybám; rychlý test čtení, který nenašel chybný ani pomalý blok |
| Samsung SSD 990 PRO 4TB | NVMe | Údaje SMART, teplota, zbývající životnost a zapsaná data; rychlý test čtení; úplný test čtení (4 TB za 21 min) |
| Samsung SSD 970 EVO 500GB | NVMe | Údaje SMART, teplota, zbývající životnost a zapsaná data; rychlý test čtení; úplný test čtení (500 GB za 3,5 min) |
| Seagate ST3160212AS (pevný disk 160 GB) | USB 3 | Údaje SMART; rychlý test čtení a rychlý test zápisu; úplný test čtení a úplný test zápisu |
| Seagate ST8000NE001 (pevný disk 8 TB) | USB 3 | Údaje SMART, teplota, počet zapnutí a hodiny provozu; úplný test čtení, který doběhl do konce za 10,5 hodiny |
| Samsung MZ7LN128HAHQ (SSD SATA 128 GB) | USB 3 | Údaje SMART, zbývající životnost a zapsaná data; rychlý test čtení; rychlý test zápisu s ověřením zpětným čtením a příkazem TRIM |
| Kingston SUV400S37120G (SSD SATA 120 GB, opotřebovaný) | USB 3 | Údaje SMART, zbývající životnost a zapsaná data; předčasné ukončení rychlého testu čtení |
| 2-Power SSD2042B (SSD SATA 256 GB; hlásí se jako SSDSW256GBS33QIRTH) | USB 3 | Údaje SMART, teplota, počet zapnutí a hodiny provozu; zbývající životnost a zapsaná data, viz poznámka níže; úplný test čtení; úplný test zápisu s ověřením zpětným čtením |
| Intel SSDSC2CW060A3 (SSD SATA 60 GB, řada 520) | USB 3 | Údaje SMART, počet zapnutí a hodiny provozu, zbývající životnost a zapsaná data, vše porovnáno s programem CrystalDiskInfo, viz poznámka níže; úplný test čtení; úplný test zápisu s ověřením zpětným čtením; opakování pomalých bloků a jednoho chybného bloku |
| Western Digital WD10SPZX (pevný disk 1 TB, 5400 ot./min) | USB 3 | Údaje SMART, teplota, počet zapnutí a hodiny provozu, porovnáno s programem CrystalDiskInfo; stav Dobrý s poznámkou o jedné ojedinělé neopravitelné chybě; úplný test čtení a úplný test zápisu, viz poznámka níže |
| Western Digital WD5000LPCX (pevný disk 500 GB, 5400 ot./min) | USB 3 | Údaje SMART, teplota, počet zapnutí a hodiny provozu; oba testy po sobě přes celý disk v pořadí zápis, pak čtení |
| Western Digital WD5000AAKX (pevný disk 500 GB, opotřebovaný, s čekajícími a neopravitelnými sektory) | USB 3 | Údaje SMART: stav Pozor. Úplný test čtení ukázal pomalé bloky a došel na 90 %; pak se dokovací stanice odpojila a test skončil, ve verzi, která po odpojení ještě neuměla pokračovat |

„Ověřeno“ tu znamená, že hodnoty, které program ukázal, byly věrohodné a odpovídaly si navzájem i typu a stáří disku. S jiným diagnostickým nástrojem se neporovnávaly až na dvě výjimky: disk Intel 520 popsaný níže a disk WD10SPZX, oba porovnané s programem CrystalDiskInfo.

Disk 2-Power je zvláštní případ. Výrobce k němu popis atributů SMART nezveřejňuje a nezná ho ani databáze disků nástroje smartmontools. Zbývající životnost program bere z atributu A9, ale jen proto, že tato hodnota souhlasí s počty přemazání buněk, které disk hlásí v atributech A3, A4 a A6. U disku neznámé značky, kde tyto údaje nesouhlasí, se zbývající životnost nezobrazí.

Zapsaná data se berou z atributu F1. Že je tento disk počítá v gibibajtech, je změřeno: úplný test zápisu zapsal celou kapacitu (238,5 GiB) a počitadlo se zvýšilo o 238. U jiného disku neznámé značky se stejnou sadou atributů se zapsaná data zobrazí jen tehdy, když neodporují opotřebení, které disk hlásí; jinak se neuvedou.

Disk WD10SPZX ukazuje omezení testu čtení u některých pevných disků. Úplný test čtení na něm běžel průměrně 256 MB/s, tedy rychleji, než 2,5" disk s 5400 otáčkami dokáže číst z ploten. Disk se šindelovým zápisem (SMR) nejspíš podporuje TRIM a na prázdná místa odpověděl, aniž by je četl. Úplný test zápisu, který následoval, trval 3 h 5 min (asi 90 MB/s) a skončil bez chyby a počitadla chyb SMART se nezměnila. Po něm vyšlo čtení na pěti místech disku na 78 až 122 MB/s, tedy skutečnou rychlost ploten. Úplný test čtení zapsaného disku už neproběhl. Proto teď oba testy po sobě začínají na pevném disku zápisem a test čtení taková prázdná místa hlásí.

Zvláštní případ je i disk Intel 520. Jeho řadič (SandForce) hlásí pod atributem BB, který se jmenuje Neopravitelné chyby, četnost chyb čtení. Velké číslo v tomto atributu není počet chyb, ale počet sektorů přečtených od zapnutí disku: po úplném testu čtení bylo těsně nad počtem sektorů, které disk má, a při samotném zápisu se neměnilo. Verze 1.0.0 ho považovala za chyby a u zdravého disku ukázala stav Pozor. Od verze 1.0.1 program bere počet chyb z horní části údaje, kam ho klade popis atributů řadičů SandForce. Ta byla zatím vidět jen nulová, takže to, co program ukáže při skutečných chybách na takovém disku, ověřeno není. Disk také ke svým hodinám provozu přičítá 894 803. Program je odečítá a výsledek se shoduje s programem CrystalDiskInfo, stejně jako zbývající životnost a zapsaná data. Že disk počítá zapsaná data v jednotkách po 32 MiB, je změřeno: zatímco test zápisu zapsal 17,6 GB, počitadlo se zvýšilo o 525 jednotek, což je 17,6 GB.

Zprávy z jiného hardwaru jsou velmi vítané, viz níže.

## Jak přispět

Hlášení chyb, nápady i pull requesty jsou vítané. Nejdřív si prosím přečtěte [CONTRIBUTING.md](CONTRIBUTING.md) (anglicky). Projekt spravuje [Petr Mlejnek](https://github.com/PetrMlejnek), který rozhoduje, co se začlení.

Nástroj je inspirován programy CrystalDiskInfo, HD Tune a HDDScan a snaží se být jednodušší na používání.

## Podpořit autora

Program je zdarma a zdarma zůstane: nic v něm není zamčené a sám o peníze nikdy nežádá. Pokud vám pomohl, můžete autorovi poděkovat dobrovolným příspěvkem na [ko-fi.com/petrmlejnek](https://ko-fi.com/petrmlejnek). Stejný odkaz, **Podpořit autora**, je na spodním řádku okna. Příspěvek je poděkování; nezakládá nárok na podporu ani na záruku.

## Licence

[MIT](LICENSE). Program je poskytován bez jakékoli záruky. Používáte ho na vlastní riziko, zejména test zápisu.

Na ikonu programu se licence nevztahuje. Znak na ní vychází z ochranné známky Petra Mlejnka a nesmí se používat nikde jinde. Podrobnosti jsou v souboru [TRADEMARK.md](TRADEMARK.md).
