# Testy povrchu podrobně

[← Zpět na hlavní stránku](../README.cs.md) · [English](surface-tests.md) · **Česky**

| | Rychlý test | Úplný test |
|---|---|---|
| Co kontroluje | 2 500 vzorků rozložených rovnoměrně po celém disku | Každý sektor |
| Jak dlouho trvá | Sekundy až minuty | Hodiny |
| Kdy ho použít | První pohled: hodně poškozený disk se ukáže hned | Než disku svěříte data |

Oba rozsahy lze spustit jako **test čtení**, **test zápisu**, nebo **oba testy po sobě**. Test jde kdykoli zastavit; u vadného disku se zastaví, až doběhne právě probíhající požadavek, což může chvíli trvat.

Pořadí obou testů po sobě záleží na disku:

- **Pevný disk: nejdřív zápis, pak čtení.** Po zápisu jsou data na všech místech, takže navazující test čtení opravdu přečte celý povrch. Trvá to stejně dlouho jako oba testy zvlášť.
- **SSD: nejdřív čtení, pak zápis.** Na SSD test zápisu zapsaná data sám přečte a porovná a nakonec disk uvolní příkazem TRIM, takže by po něm už nebylo co číst.
- **Flash disk nebo paměťová karta: nejdřív čtení, pak zápis**, ze stejného důvodu: test zápisu zapsaná data sám přečte a porovná.

Průběh se kreslí jako mapa 2 500 bloků:

| Barva | Význam |
|---|---|
| Zelená | Přečteno nebo zapsáno bez problému |
| Oranžová | Povedlo se, ale pomalu (jeden kus dat do 1 MB trval déle než 500 ms; pomalá média se posuzují podle vlastního tempa, viz níže) |
| Červená | Chyba |
| Modrá | Právě se testuje |
| Šedá | Zatím netestováno |

Ve velkém okně je každý čtvereček mapy jeden blok. Kde je místa méně, například na malém monitoru, zastupuje jeden čtvereček několik sousedních bloků a ukazuje nejhorší z nich, takže čtverečky zůstávají dobře vidět; po najetí myší se ukáže, které bloky čtvereček pokrývá.

Pod mapou je graf rychlosti podél disku, od začátku po konec.

Flash disky, paměťové karty a disky připojené přes USB 1.x jsou pomalé už z podstaty a pevná hranice 500 ms by je obarvila na oranžovo od začátku do konce. Kus dat se u nich proto počítá jako pomalý, až když trvá několikrát déle, než je u toho média ve stejném testu obvyklé: čtyřnásobek obvyklé doby při čtení a osminásobek při zápisu, nikdy však méně než 500 ms při čtení a 2 s při zápisu.

## Běží test tak rychle, jak disk umí?

Pomalý test nemusí znamenat vadný disk. Často ho brzdí něco mimo disk a program se snaží říct co.

Před **úplným testem zápisu na pevný disk** program sekundu nebo dvě měří, jak rychle disk čte na pěti místech od začátku po konec. Zdravý pevný disk zapisuje zhruba stejně rychle, jako čte, takže to je měřítko pro test zápisu:

| Údaj o rychlosti | Význam |
|---|---|
| Zelený | Zápis běží aspoň na polovině rychlosti čtení na stejném místě |
| Oranžový | Zápis běží na méně než polovině rychlosti čtení na stejném místě, nebo program ví o něčem, co test brzdí |
| Bez zvýraznění | Není s čím srovnat a nic známého test nebrzdí |

Důvod říká řádek pod stavem testu. Program zná tyto tři:

- **Disk má vypnutou vyrovnávací paměť zápisu.** Zapisuje pak několikrát pomaleji, než čte. Je to nastavení ve Windows, ne závada.
- **Pomalý port USB.** USB 2.0 přenese jen kolem 40 MB/s (podle adaptéru 30 až 45 MB/s). Program ho uvede jen tehdy, když test běží poblíž této rychlosti; starý disk, který je sám pomalejší než port, port nebrzdí.
- **Ve stejném rámečku právě pracuje i druhý disk.** Dva disky v jedné dokovací stanici se dělí o jeden čip a navzájem se zpomalují.

Když je zápis pomalý a program důvod nezná, vyjmenuje možné: disk se šindelovým zápisem (SMR), který při delším zápisu zpomaluje, nebo jiný program, který s diskem pracuje.

V grafu pod mapou je rychlost čtení změřená pro srovnání nakreslená čárkovaně a úseky, kde test běžel pomaleji, než disk umí, jsou oranžové. Po skončení testu protokol uvede, jak rychlý byl zápis proti čtení v průměru.

Testy čtení, rychlé testy a disky SSD se takto nesrovnávají, proto se u nich rychlost zvýrazní jen z důvodů, které program zná jistě (u rychlého testu zápisu k nim patří i vypnutá vyrovnávací paměť zápisu). SSD často zapisuje pomaleji, než čte, a je to v pořádku. Rychlý test skáče mezi vzorky a disk při něm většinu času přesouvá hlavy, takže i zdravý disk v něm zapisuje několikrát pomaleji, než souvisle čte. Oranžová tu nikdy neznamená chybu na disku: chyby zůstávají červené. Hranice jedné poloviny je odhad a může se upravit, až bude otestováno víc disků.

## Když je disk zjevně vadný

Vadnému disku může odpověď na jediný požadavek trvat mnoho sekund, takže test, který by čekal na každý úsek, by běžel hodiny. Program vás nenechá čekat na výsledek, který už je jasný:

- Rychlý test čtení přeskočí zbytek vzorku, jakmile je některý jeho úsek pomalý nebo nečitelný.
- Rychlý test **skončí sám**, když je pomalá nebo chybná aspoň polovina dosud prošlých bloků (a nejméně 20 z nich), nebo když je 50 bloků chybných. Výsledek pak říká, že disk je vadný, nebo špatně připojený.
- Úplný test běží dál, protože jste chtěli celý povrch, ale upozorní, že výsledek už je jasný a test můžete zastavit.
- Když běží oba testy po sobě a první skončí předčasně, druhý se nespustí.

Před každým testem a po něm si program také poznamená počitadla chyb ze SMART (přemapované, čekající a neopravitelné sektory, neopravitelné chyby, u NVMe chyby integrity dat). Pokud se některé během testu zvýšilo, výsledek to uvede.

## Když se disk během testu odpojí

Disk na kabelu USB, v rámečku nebo v dokovací stanici může na chvíli vypadnout a zase se vrátit: uvolněný kabel, slabé napájení, nebo potíže jiného disku ve stejném rámečku. Test v tu chvíli neskončí:

- Čeká na návrat disku nejdéle 60 sekund. Na stavovém řádku je vidět odpočet a do protokolu se zapíše místo, kde disk vypadl.
- Když se disk vrátí, program si ověří, že je to tentýž disk. Musí souhlasit model, sériové číslo, velikost a připojení a také kousek dat, který si test z disku pamatuje (data přečtená před výpadkem, nebo data, která už test zápisu zapsal). Windows mohou vrácenému disku dát jiné číslo; program ho následuje. Když si program jistý být nemůže, test skončí. Test zápisu nikdy nepokračuje na disku, který nedokáže určit, a na disku, který nehlásí sériové číslo, nepokračuje vůbec.
- Místo, na kterém disk vypadl, se zkusí ještě jednou. Když projde, test pokračuje dál. Když disk na stejném místě vypadne znovu, místo se označí jako chybné a test jde dál.
- Když se disk do 60 sekund nevrátí, nebo během jednoho testu vypadne víc než 10krát, test skončí a uvede, na kterém místě.

Test, při kterém se disk odpojil, se nikdy nepočítá jako bezchybný, ani když nakonec všechna místa prošla. Výsledek uvádí, kolikrát disk vypadl a kde. Příčinou může být disk, ale stejně dobře jeho připojení, proto test zopakujte s jiným kabelem, rámečkem nebo portem.

## Opakování pomalých a chybných bloků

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

Program si místa pamatuje (nejvýš 5 000 na jeden test) jen po dobu, kdy zůstává vybraný stejný disk. Zapomene je, když vyberete jiný disk nebo program zavřete. Nové načtení seznamu disků je zachová, dokud je tam pořád tentýž disk.

## Test čtení

Čte data a hlásí místa, která nejdou přečíst nebo odpovídají pomalu. Na disku nic nemění a funguje i na disku, ze kterého běží Windows.

## Test zápisu

**Po testu zápisu jsou data na disku ztracena.** I rychlý test zápisu, který přepisuje jen vzorky, zruší všechny oddíly a souborový systém. Bezpečné smazání to ale není: po rychlém testu zůstává většina starých dat na disku fyzicky zapsaná a nástroje pro obnovu je dokážou najít.

- Na pevný disk zapisuje nuly. Zpětně je nečte; aby se zapsaný disk i přečetl, pusťte oba testy po sobě.
- Na SSD zapisuje náhodná data, pak je přečte zpět a porovná a nakonec celý disk uvolní příkazem TRIM. Úplný zápis spotřebuje jeden přepisovací cyklus SSD z několika set až tisíců, které disk vydrží.
- Na flash disk nebo paměťovou kartu zapisuje náhodná data a po zapsání všeho je přečte zpět a porovná. Příkaz TRIM se nepoužívá. Tak se pozná i padělek, který udává větší kapacitu, než jakou má: každý zápis přijme bez chyby a data potichu ztratí. Výsledek pak řekne, že kapacita je nepravdivá, a odhadne tu skutečnou. Kapacitu prokáže jen úplný test; rychlý kontroluje vzorky.
- Po testu je disk prázdný. Před dalším použitím ho inicializujte a naformátujte ve Správě disků.

Pojistky:

- Test zápisu se nenabízí pro disk, na kterém jsou Windows, pro disk, ze kterého počítač startuje (ten s oddílem EFI nebo „Rezervováno systémem“; může to být jiný disk), ani pro disk, ze kterého program běží.
- Před spuštěním se zobrazí okno s modelem, kapacitou, sériovým číslem a svazky, které na disku v tu chvíli jsou, a musíte zaškrtnout, že rozumíte smazání dat.
- Po potvrzení a ještě jednou těsně před zrušením oddílů program ověří, že jde pořád o tentýž disk na tomtéž místě. Když se disk při otevřeném potvrzení odpojí nebo vymění, nic se nezapíše.

