# Critical Listening Lab – plan proširenja s 8 novih vježbi

## 1. Cilj i pristup

Cilj je proširiti postojeću aplikaciju s osam novih vježbi kritičkog slušanja, uz zadržavanje postojeće arhitekture, napretka studenata, sustava razina i testiranja.

**Osnovno pravilo implementacije:** novih osam vježbi ne treba razvijati kao osam neovisnih sustava. Treba izraditi zajedničku infrastrukturu za:

- generiranje nasumičnih zadataka i procesiranih audio primjera
- reprodukciju izvornog, ciljnog i studentski procesiranog zvuka
- prikupljanje različitih tipova odgovora
- vrednovanje odgovora uz toleranciju pogreške
- konfiguriranje težine kroz razine
- prikazivanje rezultata i točnih postavki nakon završetka zadatka.

Postojeće EQ i Compression vježbe moraju nastaviti raditi bez regresija.

## 2. Nove vježbe i tipovi zadataka

Predloženi tipovi vježbi:

| Oznaka | Vježba | Tip odgovora |
|---|---|---|
| EX01 | EQ Boost – prepoznavanje frekvencije | Frekvencija u Hz |
| EX02 | EQ Cut – prepoznavanje frekvencije | Frekvencija u Hz |
| EX03 | Stereo panorama | Pozicija od -100 do +100 |
| EX04 | Detekcija promjene glasnoće | Pojačanje/gušenje u dB |
| EX05 | EQ Match | Skup EQ parametara |
| EX06 | Detekcija vremena kašnjenja | Odabir jedne od dvije opcije |
| EX07 | Parametri kompresora | Skup parametara kompresora |
| EX08 | Grubi miks | Četiri vrijednosti glasnoće |

Za svaki tip treba definirati vlastiti generator zadataka, konfiguraciju razina i evaluator odgovora.

### EX01 i EX02 – EQ Boost Frequency

**Zadatak:** student sluša neprocesirani (izvorni) i procesirani zvuk i mora procijeniti frekvenciju na kojoj je primijenjen boost ili cut.

Sučelje:
- frekvencijska skala od 20 Hz do 20 kHz
- logaritamski raspored skale
- jedan klizač za odabir frekvencije
- mogućnost odvojenog slušanja izvornog i procesiranog zvuka

Generiranje zadatka:
- nasumičan odabir audio izvora iz dopuštenih kategorija
- nasumičan odabir ciljane frekvencije
- primjena bell filtra s unaprijed definiranim Q faktorom
- nasumičan odabir frekvencije u logaritamskom prostoru, a ne linearno u Hz.

Konfiguracija razine treba sadržavati:
- minimalnu i maksimalnu frekvenciju
- raspon boosta ili cuta u dB
- Q faktor
- dopuštenu pogrešku u logaritamskom obliku
- dopuštene kategorije audio izvora.

Težina raste tako da se:
- smanjuje količina boosta/cuta
- smanjuje dopuštena frekvencijska pogreška

Jedan nivo vježbe se sastoji od 10 ovakvih ponavljanja. Potrebno je ispravno odgovoriti na 7/10 za "otključavanje" sljedećeg nivoa.

**Vrednovanje:** usporediti ciljanu i odabranu frekvenciju u logaritamskom prostoru.
Frekvencijska skala i tolerancija odgovora

Frekvencijska skala mora biti logaritamska, u rasponu od 20 Hz do 20 kHz.

Svaka oktava mora zauzimati jednaku vizualnu širinu na X osi. Time se osigurava da jednaka relativna frekvencijska udaljenost uvijek odgovara jednakoj vizualnoj udaljenosti, neovisno o apsolutnoj frekvenciji.

Tolerancija odgovora također se definira u oktavama, a ne u apsolutnim Hz.

Primjer: tolerancija od ±0,5 oktava znači da se odgovor prihvaća ako je frekvencija unutar faktora √2 od ciljane frekvencije.

Vizualni prikaz tolerancije na frekvencijskoj skali mora uvijek imati jednaku širinu u pikselima za istu razinu težine, neovisno o ciljanoj frekvenciji.

Tolerancija se prikazuje na skali kao područje oko ciljane frekvencije. Student prije predaje odgovora ne smije vidjeti ciljanu frekvenciju, ali može vidjeti širinu tolerancije kad kursorom prelazi preko frekvencijske skale.

Tolerancija se smanjuje s povećanjem težine razine.

Vrednovanje se provodi u logaritamskom frekvencijskom prostoru, odnosno usporedbom logaritamske razlike između ciljane i odabrane frekvencije.

Odgovor je točan ako je razlika unutar tolerancije određene konfiguracijom razine.

EX01 i EX02 trebaju koristiti isti audio engine i zajedničku implementaciju. Razlikuju se po smjeru EQ obrade.

### EX02 – EQ Cut Frequency

Sve isto kao EX01, ali umjesto pojačanja (boost), koristi se gušenje (cut) frekvencija u bell filtru.

EX01 i EX02 trebaju koristiti isti audio engine i zajedničku implementaciju. Razlikuju se po smjeru EQ obrade.

Jedan nivo vježbe se sastoji od 10 ovakvih ponavljanja. Potrebno je ispravno odgovoriti na 7/10 za "otključavanje" sljedećeg nivoa.

### EX03 – Stereo Panorama

**Zadatak:** student sluša zvuk postavljen na nasumičnu poziciju u stereo polju i pokušava pogoditi njegovu poziciju.

Sučelje:
- horizontalna skala od -100 do +100
- -100 = hard left
- 0 = center
- +100 = hard right
- klizač za odabir pozicije.

Generiranje zadatka:
- nasumičan odabir odgovarajućeg audio izvora
- nasumična ciljna pan pozicija
- reprodukcija pomoću Web Audio API panning sustava
- korištenje equal-power panninga.

Jedan nivo vježbe se sastoji od 6 ovakvih ponavljanja. Potrebno je ispravno odgovoriti na 4/6 za "otključavanje" sljedećeg nivoa.

Važno: za ovu vježbu treba koristiti mono izvore ili jasno definiranu mono konverziju. Izvorni stereo materijal može sadržavati vlastite prostorne informacije i otežati pouzdano određivanje pan pozicije.

Konfiguracija razine:
- dopušteni raspon pan pozicija
- dopuštena pogreška u pan jedinicama
- dopuštene kategorije audio izvora.

**Vrednovanje:** apsolutna razlika između ciljane i odabrane pozicije.

Težina raste smanjivanjem dopuštene pogreške.

### EX04 – Gain Difference

**Zadatak:** student sluša izvorni i pojačani/utišani zvuk te mora procijeniti koliko je glasnoća promijenjena.

Sučelje:
- skala od -12 dB do +12 dB
- negativne vrijednosti predstavljaju gušenje
- pozitivne vrijednosti predstavljaju pojačanje
- 0 dB predstavlja nepromijenjenu glasnoću.

Generiranje zadatka:
- nasumičan izvorni audio materijal
- nasumična promjena glasnoće u dopuštenom rasponu
- promjena se provodi gain kontrolom
- reprodukcija izvornog i procesiranog zvuka na usporediv način.

Jedan nivo vježbe se sastoji od 6 ponavljanja. Potrebno je ispravno odgovoriti na 4/6 "otključao" sljedeći nivo.

Konfiguracija razine:
- raspon mogućih promjena glasnoće
- dopuštena pogreška u dB
- dopuštene kategorije izvora.

**Važno za audio engine:** ne smije se primijeniti automatska normalizacija koja bi uklonila ciljanu razliku u glasnoći. Potrebno je osigurati dovoljno headrooma kako veće pozitivne vrijednosti ne bi uzrokovale clipping.

### EX05 – EQ Match

**Zadatak:** student može poslušati izvorni i EQ procesirani zvuk. Njegov je zadatak namjestiti vlastiti EQ tako da što bolje replicira procesirani zvuk.

Sučelje:
- reprodukcija ciljanog procesiranog zvuka
- reprodukcija studentske EQ obrade
- EQ kontrole koje se mijenjaju prema razini
- gumb za potvrdu odgovora.

Predloženi razvoj po težini:

1. Samo high pass ili low pass filtar.
2. Dodani i bell filtar.
3. Kombinacija 2 različita EQ filtra.
4. Dodan i high shelf filtar.
5. Kombinacija 3 različita EQ filtra.
6. Više filtara s manjim dopuštenim odstupanjima.

Jedan nivo vježbe se sastoji od 6 ponavljanja. Potrebno je ispravno odgovoriti na 4/6 "otključao" sljedeći nivo.

Konfiguracija razine treba definirati:
- dopuštene tipove filtara
- maksimalan broj aktivnih filtara
- frekvencijske raspone
- raspon gaina
- raspon Q faktora
- dopuštenu pogrešku.

**Vrednovanje:** ne preporučujem uspoređivati isključivo pojedinačne parametre filtra. Različite kombinacije parametara mogu proizvesti vrlo sličan zvučni rezultat.

Bolje je usporediti frekvencijske odzive ciljanog i studentskog EQ-a na nizu logaritamski raspoređenih frekvencijskih točaka. Izračunati RMS razliku u dB i usporediti je s dopuštenom pogreškom za tu razinu.

Nakon potvrde odgovora studentu treba prikazati:
- točnu ciljanu EQ obradu
- njegovu EQ obradu
- usporedbu frekvencijskih odziva
- rezultat i informaciju o tome gdje je najviše odstupio.

### EX06 – Delay Time Identification

**Zadatak:** student sluša zvuk obrađen delay efektom i bira ispravnu vrijednost vremena kašnjenja između dvije ponuđene opcije.

Sučelje:
- reprodukcija ciljanog zvuka
- omogućena reprodukcija izvornog (neprocesiranog) zvuka
- dvije ponuđene vrijednosti u milisekundama
- odabir jedne od dvije opcije.

Generiranje zadatka:
- nasumičan odabir izvora
- nasumično ciljno vrijeme kašnjenja
- stvaranje druge, pogrešne opcije
- nasumičan raspored točne opcije lijevo/desno ili A/B.

Ostali parametri efekta trebaju biti kontrolirani i definirani konfiguracijom:
- feedback = 0%
- wet/dry omjer
- eventualna filtracija ponavljanja.

Konfiguracija razine:
- raspon ciljanih vremena
- minimalna razlika između dvije ponuđene vrijednosti
- eventualni raspon feedbacka i wet/dry vrijednosti.

Na početnim razinama razlika između ponuđenih vremena treba biti velika. Na naprednijima se smanjuje.

Jedan nivo vježbe se sastoji od 10 ovakvih ponavljanja. Potrebno je ispravno odgovoriti na 8/10 kako bi se "otključao" sljedeći nivo.

**Vrednovanje:** binarno, prema odabranom identifikatoru točne opcije.

### EX07 – Parametri kompresora

**Zadatak:** student sluša zvuk obrađen kompresorom te pokušava namjestiti vlastiti kompresor tako da dobije što sličniji rezultat.

Parametri:
- Ratio: 2:1, 4:1, 8:1
- Attack: 0 ms, 25 ms, 50 ms, 100 ms
- Release: 0 ms, 25 ms, 50 ms, 100 ms
- Output gain.

Sučelje:
- ciljani procesirani zvuk
- studentski procesirani zvuk
- kontrole kompresora
- mogućnost A/B usporedbe
- potvrda odgovora.

Razvoj težine:
- početne razine omogućuju odabir između samo dvije opcije
- ostali parametri unaprijed su zadani i onemogućeni
- naprednije razine otključavaju dodatne parametre i veći broj mogućnosti
- na najnaprednijim razinama student samostalno podešava sve navedene parametre.

Primjer konfiguracije početne razine:
- Ratio zaključan
- Attack zaključan
- Release: odabir 0 ms ili 100 ms
- Output gain dostupan za podešavanje.

Sljedeća razina može otključati izbor između dvije Ratio vrijednosti, dok ostali parametri ostaju zadani.

Jedan nivo vježbe se sastoji od 6 ponavljanja. Potrebno je ispravno odgovoriti na 4/6 kako bi se otključao sljedeći nivo.

**Output gain:** treba biti moguće prilagoditi izlaznu glasnoću kako bi student mogao uspoređivati kompresiju bez da ga razlika u ukupnoj glasnoći navodi na pogrešan zaključak. Output gain je uvijek onemogućen i ne ulazi u procjenu ispravnosti studentskog rješenja.

Konfiguracija razine:
- ciljani raspon parametara
- parametri koji su zaključani
- dostupne vrijednosti za svaki otključani parametar
- fiksni threshold i knee, ako se ne obrađuju kao zadaci.

**Vrednovanje:** diskretne parametre usporediti s ciljanim vrijednostima. Po potrebi se može dodati i usporedba rezultirajućeg zvuka, odnosno envelope/gain reduction ponašanja.

Za ponovljivost rezultata treba provjeriti postojeći compressor engine. Ako se koristi `DynamicsCompressorNode`, treba testirati razlike među preglednicima. Za potpuno kontrolirano ponašanje razmotriti vlastiti `AudioWorklet` compressor processor.

Vrijednost 0 ms treba jasno mapirati na najmanje podržano vrijeme reakcije procesora, ako sam audio engine ne može ostvariti matematički nulu.

### EX08 – Rough Mix Memory

**Zadatak:** student sluša pjesmu s nasumičnim balansima četiri stem-a, a zatim pokušava rekreirati isti miks po sjećanju.

Stemovi:
- bubnjevi
- gitare
- bas
- vokal.

Tijek vježbe:

1. Generira se nasumičan miks svih četiriju stemova.
2. Student sluša ciljani miks.
3. Student završava slušanje i prelazi na rekonstrukciju.
4. Ciljani miks više nije dostupan za ponovnu reprodukciju.
5. Student podešava glasnoću četiriju stemova.
6. Može slušati vlastiti miks koliko god puta želi.
7. Potvrđuje odgovor.
8. Dobiva rezultat te može poslušati (i vidjeti) ispravno postavljene razine.

Jedan nivo vježbe se sastoji od 6 ovakvih ponavljanja. Potrebno je ispravno odgovoriti na 4/6 kako bi se otključao sljedeći nivo.

**Važno:** zabranu ponovnog slušanja ciljanog miksa ne treba implementirati samo kao skrivanje gumba u Reactu. Stanje zadatka treba pratiti i backend. Nakon prelaska u fazu rekonstrukcije backend više ne smije omogućiti novo dohvaćanje ciljanog miksa kroz normalni tijek aplikacije.

To, naravno, ne može spriječiti korisnika da tehnički snimi ili preuzme zvuk koji je već čuo. Cilj je dosljedno provesti pravilo unutar aplikacije.

Sučelje:
- četiri fadera glasnoće
- vrijednosti u dB
- reprodukcija studentskog miksa
- potvrda odgovora.

Konfiguracija razine:
- raspon glasnoće pojedinih stemova
- dopuštena pogreška
- trajanje audio isječka
- eventualna ograničenja razlike između stemova.

**Vrednovanje:** usporediti relativne glasnoće sva četiri stem-a. Zajednička promjena glasnoće cijelog miksa ne bi trebala bitno utjecati na rezultat. Praktična metrika je RMS razlika između relativnih gain vrijednosti ciljanog i studentskog miksa, nakon uklanjanja zajedničkog gain pomaka.

Potrebno je osigurati da su svi stemovi:
- vremenski poravnati
- jednake duljine
- istog početka i kraja
- pripremljeni za reprodukciju bez dodatnih vremenskih pomaka.

Za ovu vježbu preporučujem kraće isječke, primjerice 10–15 sekundi, kako zadatak ne bi postao nepotrebno dug.

---

## 3. Zajednička tehnička arhitektura

Ovo je najvažniji dio proširenja. Prije implementacije pojedinih vježbi potrebno je dogovoriti zajednički način rada.

### 3.1 Backend

Zadržati postojeće komponente i proširiti ih prema potrebi:

- `ExerciseType` – novi tipovi vježbi
- typed config records za konfiguracije pojedinih tipova
- `IQuestionGenerator` implementacije za nove zadatke
- zajednički evaluator odgovora ili zasebni evaluatori prema tipu zadatka
- postojeći `TestSessionService`
- postojeći progression i scoring sustav
- postojeći sustav `AudioToken`-a.

Nove numeričke vrijednosti enum-a treba dodati eksplicitno, bez promjene ili ponovnog korištenja postojećih vrijednosti. To je važno zbog već spremljenih podataka u bazi.

### 3.2 Konfiguracije razina

Težina ne smije biti hardkodirana u React komponentama ili generatorima.

Svaka razina mora imati konfiguraciju koja određuje:
- raspon mogućih parametara
- dopuštenu pogrešku
- broj dostupnih opcija
- dopuštene audio kategorije
- eventualna ograničenja procesora.

Predloženi config records:

- `EqFrequencyConfig` – koristi se za Boost i Cut
- `StereoPanConfig`
- `GainDifferenceConfig`
- `EqMatchConfig`
- `DelayTimeConfig`
- `CompressorMatchConfig`
- `RoughMixConfig`.

Konfiguracije trebaju se tipizirano deserijalizirati prema tipu vježbe, umjesto da se kroz aplikaciju prenose nevalidirani JSON objekti.

### 3.3 Generiranje zadataka

Svaki generator treba:
1. pročitati konfiguraciju razine
2. odabrati odgovarajući audio izvor
3. generirati ciljane parametre
4. pripremiti audio zadatak
5. pripremiti privatni ključ za vrednovanje
6. vratiti studentu samo podatke potrebne za prikaz i reprodukciju.

Randomizacija mora biti ponovljiva za već generirani zadatak. Ako se student vrati na aktivni zadatak ili osvježi stranicu, ne smije dobiti drugi cilj umjesto prethodno generiranog.

### 3.4 Zaštita točnih odgovora

Točne ciljane frekvencije, pan vrijednosti, gain vrijednosti i postavke procesora ne smiju biti uključene u javni DTO prije potvrde odgovora.

Treba zadržati razdvajanje:
- podataka potrebnih klijentu za prikaz zadatka
- privatnih podataka potrebnih backendu za vrednovanje.

Za ciljane procesirane zvukove treba iskoristiti postojeći koncept `AudioToken`-a. Prilikom audita treba utvrditi kako je trenutačno riješeno renderiranje audio zadataka i odabrati način koji ne izlaže ciljane parametre kroz običan API odgovor.

Ako se ciljna obrada radi u pregledniku, njezini parametri bit će dostupni iskusnijem korisniku kroz razvojne alate. To treba uzeti u obzir pri odluci o implementaciji.

### 3.5 Vrednovanje

Svaki tip zadatka mora imati jasno definiranu metodu evaluacije.

| Vježba | Metrika |
|---|---|
| EQ Boost/Cut | Razlika frekvencije u Hz |
| Stereo Panorama | Apsolutna razlika pan vrijednosti |
| Gain Difference | Apsolutna razlika u dB |
| EQ Match | RMS razlika frekvencijskih odziva u dB |
| Delay | Točnost odabira |
| Parametri kompresora | Točnost diskretnih parametara i tolerancija output gaina |
| Rough Mix | RMS razlika relativnih gain vrijednosti |

Evaluator treba vratiti rezultat u obliku koji može koristiti postojeći progression i scoring sustav.

Za svaku vježbu treba odvojiti:
- rezultat koji služi za određivanje točnosti odgovora
- detaljne informacije za povratnu informaciju studentu.

### 3.6 Audio infrastruktura na frontendu

Prije razvoja pojedinih ekrana treba provjeriti može li se postojeći audio sustav proširiti zajedničkim modulima.

Potrebne funkcionalnosti:

- reprodukcija izvornog zvuka
- reprodukcija ciljanog procesiranog zvuka
- reprodukcija studentskog procesiranog zvuka
- A/B prebacivanje
- sinkronizirana reprodukcija
- parametarsko procesiranje u stvarnom vremenu
- kontrola gaina
- EQ filtri
- stereo panning
- delay
- kompresor
- miksanje više stemova.

Treba ponovno koristiti postojeći `AudioContext`, cache, playback engine i zaštitu od klikova/popsova. Ne stvarati zaseban `AudioContext` za svaku komponentu.

Promjene parametara tijekom reprodukcije trebaju koristiti odgovarajuće audio rampe kako bi se izbjegli klikovi.

### 3.7 Audio izvori i kategorije

Potrebno je provjeriti postojeći model `AudioSource` i `AudioAsset` te ga po potrebi proširiti metapodacima za kategorije:

- Full Mix
- Drums
- Acoustic Guitar
- Guitar
- Bass
- Vocal.

Nije nužno da svaka vježba koristi sve kategorije. Svaka konfiguracija razine određuje koje kategorije smije koristiti.

Izbor izvora mora biti slučajan među odgovarajućim assetima, ali uvijek mora biti zabilježen uz generirani zadatak.

Posebno provjeriti:
- dostupnost mono izvora za pan vježbu
- kvalitetu i glasnoću svih stemova za Rough Mix
- dovoljan headroom za gain i EQ zadatke
- duljinu i loopabilnost isječaka.

---

## 4. Predložene faze implementacije

Faze se implementiraju redom. Svaka završava buildom, testovima i pregledom rezultata prije prelaska na sljedeću.

### PHASE A – Audit postojeće implementacije i detaljna specifikacija

**Cilj:** utvrditi gdje se novih osam vježbi uklapa u stvarni postojeći kod.

Cursor treba pregledati:
- Domain entitete i enum-e
- typed konfiguracije postojećih vježbi
- generatore zadataka
- `TestSessionService`
- scoring i progression
- API DTO-e i endpointove
- sustav `AudioToken`-a i audio storage
- React routing i postojeće ekrane
- audio context i playback engine
- postojeću EQ i Compression implementaciju.

Rezultat:
- dokument s postojećim komponentama koje se mogu ponovno koristiti
- popis potrebnih promjena
- prijedlog novih klasa i konfiguracija
- prijedlog novih endpointova, samo ako su potrebni
- redoslijed implementacije
- procjena utjecaja na postojeće testove i bazu.

**U ovoj fazi ne mijenjati kod.**

Posebno treba donijeti odluku o broju pitanja po testnoj sesiji. Postojeći test engine prema planu koristi 14 pitanja. To je prikladno za jednostavne zadatke, ali EQ Match, Parametri kompresora i Rough Mix mogu zahtijevati više vremena po pitanju. Preporuka je da broj pitanja bude konfigurabilan po tipu vježbe, umjesto da se bez razmišljanja svaka nova vježba prisilno uklopi u 14 pitanja.

### PHASE B – Zajednička infrastruktura za nove vježbe

**Backend:**
- dodavanje novih tipova vježbi
- nove typed konfiguracije
- proširenje generatora pitanja
- zajednički model odgovora za numeričke, višestruke i višepojasne zadatke
- zajednička logika evaluacije gdje je moguće
- privatno čuvanje ciljanih parametara
- podrška za randomizaciju i trajnost generiranih zadataka.

**Frontend:**
- zajednički prikaz audio zadatka
- zajedničke playback kontrole
- podrška za numerički klizač
- podrška za izbor između dvije opcije
- podrška za višestruke parametre
- zajednički prikaz rezultata i povratnih informacija.

**Testovi:**
- svi postojeći testovi i dalje prolaze
- postojeći EQ i Compression zadaci nisu promijenili ponašanje
- novi tipovi konfiguracija ispravno se deserijaliziraju
- točni odgovori nisu dostupni u javnim DTO-ima
- generirani zadatak ostaje isti nakon ponovnog dohvaćanja aktivne sesije.

### PHASE C – EQ Boost i EQ Cut Frequency

Implementirati EX01 i EX02 kroz zajedničku infrastrukturu.

Redoslijed:
1. Konfiguracija razina.
2. `EqFrequencyQuestionGenerator`.
3. Generiranje ciljane frekvencije.
4. Odabir random audio izvora.
5. Ciljana EQ obrada.
6. Backend evaluator.
7. React skala frekvencija.
8. Audio reprodukcija.
9. Prikaz rezultata.

Testirati logaritamsku distribuciju frekvencija, granice 20 Hz i 20 kHz te toleranciju u centima.

### PHASE D – Stereo Panorama i Gain Difference

Implementirati EX03 i EX04.

Redoslijed:
1. Konfiguracije razina.
2. Generator pan zadataka.
3. Panning audio engine.
4. Pan UI i evaluator.
5. Generator gain zadataka.
6. Gain audio engine.
7. Gain UI i evaluator.
8. Testiranje clippinga i headrooma.

### PHASE E – Delay Time Identification

Implementirati EX06.

Redoslijed:
1. Konfiguracija razina.
2. Generator ciljane delay vrijednosti i distraktora.
3. Delay audio engine.
4. Prikaz dvije ponuđene vrijednosti.
5. Evaluacija odgovora.
6. Testiranje raspona vremena i različitih razina težine.

### PHASE F – EQ Match

Implementirati EX05.

Redoslijed:
1. Definirati podržane tipove EQ filtara.
2. Implementirati konfiguraciju dostupnih filtara po razini.
3. Implementirati generiranje ciljane EQ obrade.
4. Proširiti EQ engine za više istodobnih filtara.
5. Izraditi studentsko EQ sučelje.
6. Implementirati usporedni playback.
7. Implementirati evaluator frekvencijskog odziva.
8. Implementirati prikaz točne obrade nakon potvrde.
9. Testirati različite kombinacije filtara.

### PHASE G – Parametri kompresora

Implementirati EX07.

Redoslijed:
1. Pregledati postojeći compressor engine.
2. Definirati fiksne i promjenjive parametre.
3. Definirati konfiguracije dostupnih opcija po razini.
4. Implementirati generator ciljanih postavki kompresora.
5. Implementirati studentske kontrole.
6. Implementirati A/B reprodukciju.
7. Implementirati output gain kontrolu i evaluaciju.
8. Implementirati vrednovanje parametara.
9. Testirati ponašanje na svim podržanim preglednicima.

### PHASE H – Rough Mix Memory

Implementirati EX08.

Redoslijed:
1. Provjeriti stemove i njihovu vremensku usklađenost.
2. Definirati konfiguracije razina.
3. Implementirati generator nasumičnog miksa.
4. Implementirati zajedničku reprodukciju četiri stem-a.
5. Implementirati četverokanalni mixer UI.
6. Implementirati stanje slušanja i stanje rekonstrukcije.
7. Implementirati backend zabranu ponovnog dohvaćanja ciljanog miksa nakon zaključavanja.
8. Implementirati evaluator relativnih gain vrijednosti.
9. Testirati osvježavanje stranice, ponovni ulazak u zadatak i pokušaje ponovnog slušanja reference.

### PHASE I – Progression, seed i integracija

- dodati nove vježbe u postojeće module i progression tree
- dodati početne konfiguracije razina
- definirati unlock zahtjeve
- osigurati da se napredak evidentira na isti način kao za postojeće vježbe
- provjeriti prikaz rezultata
- provjeriti dostupnost modula i cohort pravila
- testirati cijeli tijek od otvaranja zadatka do evidentiranja rezultata.

### PHASE J – Testiranje i polish

Testirati:
- Chrome
- Firefox
- Edge
- Safari, gdje je podržan
- desktop i tablet prikaz
- različite audio izlaze i sample rateove
- prekid i ponovno pokretanje reprodukcije
- brzo mijenjanje parametara
- audio cleanup i oslobađanje resursa
- clipping i headroom
- sinkronizaciju stemova
- nasumično generiranje i reproduktivnost zadataka
- API zaštitu točnih odgovora
- regresije na postojećim EQ i Compression vježbama.