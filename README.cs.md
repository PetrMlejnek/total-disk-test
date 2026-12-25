# Total Disk Test

**Bezplatná kontrola pevných disků a SSD pro Windows: stav podle SMART, teplota a test povrchu s mapou vadných bloků. Jeden malý soubor, nic se neinstaluje.**

[![Poslední verze](https://img.shields.io/github/v/release/PetrMlejnek/total-disk-test?label=verze)](https://github.com/PetrMlejnek/total-disk-test/releases/latest)
[![Počet stažení](https://img.shields.io/github/downloads/PetrMlejnek/total-disk-test/total?label=sta%C5%BEen%C3%AD)](https://github.com/PetrMlejnek/total-disk-test/releases)
[![Licence: MIT](https://img.shields.io/github/license/PetrMlejnek/total-disk-test?label=licence)](LICENSE)

**[Stáhnout](https://github.com/PetrMlejnek/total-disk-test/releases/latest)** · [English](README.md) · **Česky**

![Total Disk Test se selhávajícím pevným diskem: stav Špatný a úplný test čtení s chybnými a pomalými bloky](docs/screenshot-failing-hdd.png)

*Selhávající pevný disk: jeho vlastní údaje o stavu říkají Špatný a úplný test čtení našel nečitelné bloky (červené) a pomalé bloky (oranžové). Snímek je z anglického rozhraní, program umí i češtinu. Ukazuje vymyšlená ukázková data, ne skutečný disk.*

Total Disk Test čte údaje o stavu, které si disk vede sám (SMART), sleduje jeho teplotu a vytížení a testuje povrch čtením nebo zápisem. Je to jeden malý program, nic se neinstaluje. Rozhraní je ve 14 jazycích.

- Řekne **Dobrý, Pozor nebo Špatný** obyčejnými slovy a uvede důvod, místo aby vás nechal s tabulkou čísel.
- **Rychlý test** zhruba za minutu, **úplný test** každého sektoru, když potřebujete jistotu. Mapa ukáže, kde jsou chybné a pomalé bloky.
- Rozezná **padělaný flash disk**, tedy takový, který udává větší kapacitu, než má (nově od verze 1.1.1).
- Funguje se **SATA, NVMe, rámečky USB, flash disky a paměťovými kartami** a také s **disky IDE až z roku 1989**.
- **Windows 7 až 11**, 32bitové i 64bitové. Nikdy se nepřipojuje k internetu. Otevřený zdrojový kód s licencí MIT.

> **Test zápisu smaže disk.** Test čtení na disku nic nemění. Test zápisu zruší všechny oddíly a přepíše data, proto ho pouštějte jen na disk, jehož obsah už nepotřebujete. Podrobnosti jsou v části [Test zápisu](docs/surface-tests.cs.md#test-zápisu).

## Co ukazuje

- **Stav disku**: Dobrý, Pozor nebo Špatný, vyhodnocený z dat SMART, s důvodem napsaným běžnou řečí. Funguje s disky SATA, USB i NVMe.
- **Všechny disky na první pohled**: seznam disků označí každý disk barvou jeho stavu, takže problém uvidíte, aniž byste disky proklikávali.
- **Teplota**: aktuální hodnota a průběžně aktualizovaný graf, takže vidíte, jak se disk během testu zahřívá.
- **Vytížení disku**: graf s procenty a rychlostí čtení a zápisu, podobně jako ve Správci úloh.
- **Počet zapnutí** a **hodiny provozu**.
- **Zbývající životnost SSD** a **celkem zapsaná data** (jen u SSD).
- **Všechny atributy SMART** s hodnotami, prahy a stavem každého z nich; stav má zelený, oranžový nebo červený čtvereček, takže je problém vidět na první pohled. **Každý údaj je vysvětlený běžnou řečí**: najeďte na řádek myší nebo na něj klikněte a přečtete si, co znamená a kdy je důvod se znepokojit.
- **Vlastní test disku (self-test)**, krátký a rozšířený: program ho spustí, ukazuje průběh a přečte výsledek, i když test dříve spustil jiný nástroj. Viz [Vlastní test disku](#vlastní-test-disku-self-test).
- **Upozornění na pomalý port USB**: když je disk připojen přes USB 2.0, program to oznámí a doporučí rychlejší port, protože test by trval zbytečně dlouho.
- **Poznámka, když má disk vypnutou vyrovnávací paměť zápisu**: takový disk zapisuje několikrát pomaleji, než čte. Je to nastavení, ne závada, a program to uvede a poradí, kde se ve Windows zapíná, aby pomalý test zápisu nevypadal jako vadný disk.
- **Zvýraznění rychlosti, když test něco brzdí**: údaj o rychlosti během testu zoranžoví, když test běží pomaleji, než disk umí, a řádek pod ním řekne proč: vypnutá vyrovnávací paměť zápisu, pomalý port USB, nebo druhý disk, který právě pracuje ve stejném rámečku. Při úplném testu zápisu na pevný disk program srovnává zápis s rychlostí, jakou tentýž disk na stejném místě čte; zelená znamená, že si obě odpovídají.

![Total Disk Test s opotřebeným SSD: stav Špatný, zbývají 3 % životnosti a rychlý test čtení s chybnými a pomalými bloky](docs/screenshot-failing-ssd.png)

*Opotřebené SSD, kterému zbývají 3 % životnosti, po rychlém testu čtení. I tento snímek ukazuje vymyšlená ukázková data.*

![Total Disk Test v tmavém vzhledu: tabulka SMART selhávajícího pevného disku](docs/screenshot-dark.png)

*Tmavý vzhled, tady s tabulkou SMART selhávajícího pevného disku z prvního snímku.*

## Testy povrchu

| | Rychlý test | Úplný test |
|---|---|---|
| Co kontroluje | 2 500 vzorků rozložených rovnoměrně po celém disku | Každý sektor |
| Jak dlouho trvá | Sekundy až minuty | Hodiny |
| Kdy ho použít | První pohled: hodně poškozený disk se ukáže hned | Než disku svěříte data |

Oba rozsahy lze spustit jako **test čtení**, **test zápisu**, nebo **oba testy po sobě**. Test jde kdykoli zastavit; u vadného disku se zastaví, až doběhne právě probíhající požadavek, což může chvíli trvat.

Mapa ukazuje každý blok zeleně (v pořádku), oranžově (pomalý), červeně (chyba), modře (právě se testuje) nebo šedě (zatím netestováno).

**Podrobnosti** jsou na stránce [Testy povrchu podrobně](docs/surface-tests.cs.md): pořadí obou testů, pomalá média, co se děje, když disk selhává nebo se odpojuje, opakování pomalých a chybných bloků a co přesně dělá test čtení a test zápisu.

## Vlastní test disku (self-test)

Na záložce SMART je řádek *Vlastní test disku* s tlačítky *Krátký*, *Rozšířený* a *Zastavit*. Vlastní test je kontrola, kterou disk provádí sám svou elektronikou; program ji jen spustí a přečte výsledek. Data na disku se nemění.

- **Krátký** trvá minutu až dvě a prověří elektroniku, mechaniku a malou část povrchu.
- **Rozšířený** přečte celý povrch. Jak dlouho potrvá, píše tlačítko; čas udává sám disk (u SSD asi půl hodiny, u velkého plotnového disku mnoho hodin).

Test běží uvnitř disku, takže můžete dál pracovat a program můžete i zavřít: příště řádek ukáže, jak test dopadl, i když ho spustil jiný nástroj. Vypnutí počítače test přeruší. Nespouštějte vlastní test zároveň s testem povrchu, jen by se navzájem zdržovaly.

**Čím se liší od testu povrchu.** Při vlastním testu disk hodnotí sám sebe a ohlásí jediný výsledek: bez chyb, nebo která část selhala a u nečitelného místa první vadný sektor. Neukazuje mapu, rychlosti ani pomalé bloky a nikdy nezapisuje. Vlastní test zpravidla skončí u prvního nečitelného místa, takže ohlásí jen to jedno; test čtení povrchu pokračuje dál a ukáže na mapě všechna. Test povrchu provádí program stejnou cestou, jakou jdou vaše data, takže odhalí i vadný kabel, port nebo adaptér. Neúspěšný vlastní test je v řádku červeně; dlaždice stavu dál ukazuje stav podle SMART.

**Omezení.** Flash disky, paměťové karty a velmi staré disky vlastní test nemají a některé USB adaptéry příkaz nepředají; řádek to pak napíše. Některé disky si nezapíšou, kdy test běžel (viděno na SSD Intel 520); řádek pak ukáže výsledek bez stáří. U disků NVMe dovolují Windows vlastní test od verze 10 1903 a po spuštění jednoho vlastního testu dovolí spustit další až zhruba za deset minut (zastavit běžící test jde hned); program to v takovém případě napíše.

## Stažení a spuštění

1. Stáhněte program ze stránky [Releases](https://github.com/PetrMlejnek/total-disk-test/releases): `TotalDiskTest.exe` pro Windows 10 a 11, nebo `TotalDiskTest-Win7.exe` pro Windows 7. Program si můžete také sestavit sami, viz [Sestavení ze zdrojového kódu](#sestavení-ze-zdrojového-kódu).
2. Spusťte ho. Program není digitálně podepsaný, takže Windows mohou při prvním spuštění staženého souboru zobrazit upozornění „Systém Windows ochránil váš počítač“: zvolte **Další informace** a pak **Přesto spustit**. Chcete-li mít jistotu, že jde o zveřejněný soubor, porovnejte jeho kontrolní součet SHA-256 s tím, který je uveden v poznámkách k vydání (v příkazovém řádku: `certutil -hashfile TotalDiskTest.exe SHA256`). Windows se pak zeptají na oprávnění správce, která program potřebuje ke čtení dat SMART a k přímému přístupu na disk. Když je odmítnete, program se spustí, ale nemůže pouštět testy povrchu a u většiny disků ani číst data SMART.
3. Nahoře vyberte disk.

Na spodním řádku okna je vidět verze programu a autor. Odkaz **Aktualizace ke stažení** tam otevře v prohlížeči stránku Releases. Aktualizaci provedete tak, že stáhnete novější `TotalDiskTest.exe` a starý soubor jím nahradíte; nastavení jazyka zůstane. Program sám se k internetu nikdy nepřipojuje. Verze je také uvedena na začátku každé uložené zprávy.

Požadavky: Windows 7 nebo novější, 64bitové i 32bitové. Nic se neinstaluje: program používá .NET Framework, který už Windows mají. Od verze 1.1.1 jsou soubory dva a každý slouží 64bitovým i 32bitovým Windows:

- `TotalDiskTest.exe` pro Windows 10 a 11. Používá .NET Framework 4.x. Zatím je vyzkoušený na Windows 11, na Windows 10 ještě ne.
- `TotalDiskTest-Win7.exe` pro Windows 7. Je to tentýž program sestavený pro .NET Framework 3.5, který mají Windows 7 v sobě, takže by tam neměl potřebovat aktualizace ani připojení k internetu. Na čerstvě nainstalovaných Windows 7 to zatím potvrzené není, viz níže.

Starší verze mají jeden soubor a potřebují 64bitové Windows 10 nebo 11.

`TotalDiskTest.exe` běží i na Windows 7, ale až po instalaci .NET Frameworku 4.8, a čerstvě nainstalované Windows 7 potřebují další aktualizace, než se jeho instalátor vůbec spustí. Na jednom skutečném počítači s Windows 7 byly vyzkoušeny oba soubory; v době, kdy na něm běžel soubor pro Windows 7, už ten počítač měl nainstalovaný .NET Framework 4.8. Žádný z obou souborů nebyl vyzkoušen na Windows 8 ani 8.1. Viz [Stav projektu](docs/tested-hardware.cs.md).

## Jak disk zkontrolovat

1. Vyberte disk a podívejte se na **Stav disku**. Špatný znamená, že disk nemáte používat na nic, na čem vám záleží.
2. Spusťte **rychlý test čtení**. Červené bloky nebo hodně oranžových znamenají poškozený disk. Když test skončí sám předčasně, je disk vadný, nebo špatně připojený: zkuste jednou jiný kabel, rámeček nebo port, a pokud je výsledek stejný, disk přestaňte používat.
3. Když je rychlý test čistý a chcete mít jistotu, spusťte **úplný test čtení**.
4. U prázdného disku, nebo disku, který stejně budete mazat, jsou nejdůkladnější kontrolou **oba testy po sobě**: pevný disk se celý zapíše a pak přečte, u SSD se zapsaná data přečtou zpět a porovnají.
5. Když test skončí jen s několika pomalými nebo chybnými bloky, zjistěte tlačítkem **Zopakovat pomalé a chybné bloky**, jestli se opakují.

**Testujte vždy jen jeden disk**, hlavně když některý z disků může být vadný. Vadný disk, který se zasekne na nečitelném místě, dokáže na několik sekund zdržet i ostatní disky ve stejném rámečku nebo dokovací stanici a někdy i disky na stejném řadiči USB. Zdravý disk testovaný vedle něj pak ukazuje pomalé bloky nebo se odpojuje a jeho výsledek vypovídá spíš o sousedovi než o něm samotném. Pokud se to mohlo stát, otestujte disk znovu samostatně. Testovat dva disky najednou v jednom rámečku pro dva disky navíc skoro žádný čas neušetří: disky často sdílejí jeden čip můstku a každý pak běží zhruba poloviční rychlostí.

Během testu ukazuje tlačítko programu na hlavním panelu Windows průběh (červeně, jakmile se najde chybný blok) a po doběhnutí zabliká, takže dlouhý test může běžet na pozadí.

**Uložit zprávu…** zapíše textovou zprávu s údaji o disku, atributy SMART a výsledky testů.

**Procházíte jeden disk za druhým?** Disk připojený za běhu programu se objeví sám a rovnou se vybere, pokud v okně nejsou výsledky testu. Program si pamatuje kartu, kterou jste použili naposledy, takže může zůstat na kartě SMART. Klávesy: F5 načte disky znovu, Ctrl+S uloží zprávu, Ctrl+1 až Ctrl+3 přepínají karty. Disk bez funkce SMART (velmi staré disky, řada flash disků) má stav Neznámý: jeho kondici ukáže jen test povrchu.

## Jak číst výsledek

**Stav disku**

- **Dobrý**: SMART nehlásí žádný problém. Na řádku pod stavem přesto může být poznámka, viz neopravitelné chyby níže.
- **Pozor**: disk ještě funguje, ale jeví známky opotřebení nebo poškození. Příklady: přemístěné nebo čekající sektory na pevném disku, SSD se zbývající životností 10 % nebo méně, opakované nebo přibývající neopravitelné chyby. Zálohujte data a počítejte s výměnou.
- **Špatný**: kritický atribut dosáhl meze stanovené výrobcem, SSD zbývá 5 % životnosti nebo méně, nebo disk NVMe hlásí kritické varování. Na disk se přestaňte spoléhat.
- **Neznámý**: disk nebo jeho adaptér USB data SMART neposkytuje. Flash disky a paměťové karty je neposkytují nikdy; o nich něco řekne jen test povrchu.

**Neopravitelné chyby**

Disk si počítá, kolikrát za celou dobu provozu nedokázal data přečíst správně. Disky SATA to číslo hlásí jako neopravitelné chyby (atribut SMART BB), disky NVMe jako chyby integrity dat. Počitadlo se nikdy nenuluje, takže jedna chyba může být roky stará. Žádná norma pro něj mez neurčuje, proto má program vlastní pravidlo:

- Méně než 10 chyb: stav zůstává **Dobrý** a číslo je pod ním uvedené jako „Ojedinělé neopravitelné chyby“, u disku NVMe jako „Ojedinělé chyby integrity dat“. Vysvětlení se zobrazí po najetí myší na stav. Mějte zálohu a spusťte úplný test čtení.
- 10 chyb a více: **Pozor**.
- Číslo, které roste, zatímco program disk sleduje: **Pozor** bez ohledu na počet. Také test ohlásí, pokud se počitadlo během něj zvýšilo.

Program si číslo mezi spuštěními nepamatuje. Jestli roste v řádu týdnů, zjistíte tak, že si teď uložíte zprávu a porovnáte ji s pozdější.

Některé starší disky ukládají do tohoto atributu dvě čísla vedle sebe, takže údaj přečtený jako jedno číslo vychází v milionech, a disk přitom atribut sám hodnotí skoro plným počtem bodů. Od verze 1.1.1 bere program v takovém případě jako počet chyb jen první z obou čísel (spodních 16 bitů) a celý údaj ukazuje vedle něj v tabulce SMART i ve vysvětlení. Pozorováno to bylo na jediném disku, Samsungu SP2514N, viz [Disky, na kterých byl program vyzkoušen](docs/tested-hardware.cs.md#disky-na-kterých-byl-program-vyzkoušen); že je první číslo počtem chyb, je předpoklad.

Něco jiného jsou sektory, které pevný disk nedokáže přečíst právě teď: čekající a neopravitelné sektory znamenají **Pozor** už od prvního.

**Co je dobré vědět**

- Čistý rychlý test prošel jen vzorky. Než disku začnete věřit, pusťte úplný test.
- U flash disku nebo paměťové karty prokáže skutečnou kapacitu jen úplný test zápisu, protože jen ten zapíše každé místo a přečte ho zpět.
- U SSD test čtení doopravdy prověří jen místa, kde jsou data. Na prázdná místa odpovídá řadič disku, aniž by paměťové buňky četl. Celé SSD prověří test zápisu, který přečtená data porovnává se zapsanými.
- Totéž platí pro pevné disky, které podporují příkaz TRIM, což umí řada novějších disků se šindelovým zápisem (SMR). Na prázdná místa odpoví, aniž by četly plotny, takže test čtení může běžet rychleji, než disk doopravdy číst dokáže, a mnoho neprokáže. U disku, který můžete smazat, to řeší oba testy po sobě: když jsou na všech místech data, test čtení je opravdu přečte.
- Program řekne, když se to stalo. Test čtení si poznamená místa, která vrátila samé nuly. U pevného disku pak změří, jak rychle na nich disk odpovídá: skutečné čtení znamená přestavit hlavy a počkat na otočení ploten, což trvá několik milisekund, takže odpověď za zlomek té doby z ploten nepochází. U SSD se nic takového změřit nedá, proto se program řídí tím, jestli disk umí TRIM. Výsledek pak uvede, jakou část disku taková prázdná místa tvořila. U pevného disku je výsledkem varování místo „dokončen bez chyb“, když je to většina disku. SSD pro volné místo žádné paměťové buňky nedrží, takže tam není co číst a uložená data se přečetla všechna; u SSD je proto výsledkem varování jen tehdy, když je prázdný celý disk a test tedy neprověřil nic. V mapě tyto bloky zůstávají zobrazené jako v pořádku.
- Test, který nenajde chybu, neudělá z disku se stavem **Špatný** zdravý disk. Výsledkem je pak varování místo „dokončen bez chyb“ a je v něm uveden důvod z údajů SMART. Proč, ukazuje opotřebované SSD: co se na něj zapsalo před chvílí, přečte, ale data zapsaná dávno může ztratit. Na jednom skutečném opotřebovaném SSD už stará data přečíst nešla a úplný test zápisu hned potom prošel bez chyby.
- Žádný test nezaručí, že disk zítra neselže. Zálohujte.

## Světlý a tmavý vzhled

Tlačítkem s napůl vyplněným kolečkem vpravo nahoře, vedle přepínače jazyka, vyberete ze tří voleb: Podle systému, Světlý a Tmavý. První je výchozí: program se řídí nastavením Windows (Windows 10 a 11; starší systémy začínají světle). Během testu vzhled změnit nejde. Ve Windows 7 a 8 zůstává záhlaví okna a posuvníky světlé, protože tyto systémy jejich tmavou podobu nemají.

## Jazyk

Přepínač jazyka je vpravo nahoře. Program je v češtině, angličtině, němčině, španělštině, francouzštině, italštině, nizozemštině, polštině, brazilské portugalštině, ruštině, slovenštině, ukrajinštině, zjednodušené čínštině a japonštině. Při prvním spuštění se řídí jazykem Windows; když pro něj překlad nemá, použije angličtinu. Volba se ukládá do `%APPDATA%\TotalDiskTest\settings.ini`.

Češtinu a angličtinu psal autor. Ostatní jazyky jsou strojové překlady, které zatím žádný rodilý mluvčí nekontroloval, opravy jsou proto vítané: viz [CONTRIBUTING.md](CONTRIBUTING.md#translations). Text, který v překladu chybí, se ukáže anglicky.

## Příkazová řádka

| Parametr | Co dělá |
|---|---|
| `--report <soubor>` | Zapíše do souboru textový přehled všech disků a skončí, aniž by otevřel okno. Stejně jako okno potřebuje pro data SMART oprávnění správce: bez nich se sám spustí znovu jako správce, takže se soubor může objevit až chvíli po návratu příkazu. |
| `--lang <kód>` | Použije pro toto spuštění daný jazyk, například `--lang de`. |
| `--theme light`, `--theme dark` | Použije pro toto spuštění daný vzhled. |

Další parametry slouží k vývoji a zkoušení. Jsou popsány v [CONTRIBUTING.md](CONTRIBUTING.md) (anglicky).

## Sestavení ze zdrojového kódu

Nejsou potřeba žádné vývojové nástroje. Sestavení používá kompilátor C#, který je součástí Windows.

```
build.cmd
```

Vedle skriptu vznikne `TotalDiskTest.exe`, a pokud má počítač soubory .NET Frameworku 3.5 (funkce Windows „.NET Framework 3.5“), také `TotalDiskTest-Win7.exe`; bez nich se druhý soubor přeskočí.

## Stav projektu

Program se zkouší na skutečných discích a seznam toho, co ověřeno je a co ne, je veřejný: stránka [Co je ověřeno](docs/tested-hardware.cs.md) uvádí disky, způsoby připojení a verze Windows, na kterých byl zatím vyzkoušen.

Ve zkratce: pevné disky od 43 MB do 8 TB, disky SSD, připojení SATA, NVMe, USB a IDE, Windows 11 a 32bitové Windows 7. Na Windows 10 zatím vyzkoušen nebyl. Flash disky jsou vyzkoušené na dvou skutečných kusech; padělaný flash disk je zatím ověřený jen na napodobeninách.

Máte disk z osmdesátých nebo z počátku devadesátých let? Stránka [Jak otestovat velmi starý disk IDE](docs/very-old-disks.cs.md) popisuje krok za krokem, jak se na 32bitových Windows 7 podařilo otestovat disk o velikosti 43 MB z roku 1989.

## Jak přispět

Hlášení chyb, nápady i pull requesty jsou vítané. Nejdřív si prosím přečtěte [CONTRIBUTING.md](CONTRIBUTING.md) (anglicky). Projekt spravuje [Petr Mlejnek](https://github.com/PetrMlejnek), který rozhoduje, co se začlení.

Nástroj je inspirován programy CrystalDiskInfo, HD Tune a HDDScan a snaží se být jednodušší na používání.

## Podpořit autora

Program je zdarma a zdarma zůstane: nic v něm není zamčené a sám o peníze nikdy nežádá. Pokud vám pomohl, můžete autorovi poděkovat dobrovolným příspěvkem na [ko-fi.com/petrmlejnek](https://ko-fi.com/petrmlejnek). Stejný odkaz, **Podpořit autora**, je na spodním řádku okna. Příspěvek je poděkování; nezakládá nárok na podporu ani na záruku.

## Licence

[MIT](LICENSE). Program je poskytován bez jakékoli záruky. Používáte ho na vlastní riziko, zejména test zápisu.

Na ikonu programu se licence nevztahuje. Znak na ní vychází z ochranné známky Petra Mlejnka a nesmí se používat nikde jinde. Podrobnosti jsou v souboru [TRADEMARK.md](TRADEMARK.md).
