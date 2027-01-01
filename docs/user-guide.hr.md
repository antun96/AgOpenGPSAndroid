# Centriranje – Upute za korištenje

Centriranje je GPS navigacija za traktore na Android tabletu. Radi s AgOpenGPS modulima, mostovima i AgIO.

### Prelazak sa stare aplikacije

Do inačice 0.14 aplikacija se zvala *AgOpenGPS*. Centriranje se instalira kao nova aplikacija pored nje, pa podatke treba jednom prenijeti:

1. U staroj aplikaciji: **☰ Izbornik → Evidencija → Podaci**, napravite sigurnosnu kopiju.
2. U Centriranju: **☰ Izbornik → Evidencija → Podaci**, vratite tu kopiju.
3. Provjerite parcele i linije, zatim deinstalirajte staru aplikaciju.

## Što vam treba

- Android tablet (Android 8 ili noviji) s Bluetoothom.
- RTK prijemnik (npr. u-blox F9P) povezan preko Bluetootha putem **ESP32** ili **Raspberry Pi** uređaja.
- Za RTK: korekcije s NTRIP poslužitelja (npr. vaše bazne stanice) i mobilni internet na tabletu.
- Za isprobavanje bez traktora koristite **simulator**.

## Prvo postavljanje

1. Uparite ESP32 ili Pi u Bluetooth postavkama Androida (**Postavke → Prijemnik → Upari...** ih otvara).
2. Otvorite **☰ Izbornik → Postavke**. Odjeljci su popisani lijevo; dodirnite jedan da ga vidite:
   - **Jezik**: Sustav, English ili Hrvatski. **Boje**: *Noć* (tamno), *Dan* (svijetlo, za jako sunce) ili *Automatski* (dnevne boje od malo prije izlaska do malo poslije zalaska sunca, na mjestu traktora).
   - **Prijemnik**: odaberite upareni uređaj. *Automatski se poveži* povezuje se pri svakom pokretanju.
   - **Priključak**: svaki priključak spremite jednom (vidi *Priključci* niže).
   - **Vozilo**: položaj antene, mjereno od sredine stražnje osovine (lijevo i iza su negativni). Ako niste sigurni, ostavite 0.
   - **NTRIP**: poslužitelj, port, mountpoint, korisnik i lozinka te označite *Šalji NTRIP korekcije*.
3. Vratite se (**Natrag**) i pritisnite **Poveži**.

## Zaslon za vožnju

- **Oznaka** (gore lijevo): **RTK Fix** zeleno = centimetarska točnost, **RTK Float** narančasto = oko 30 cm, **GPS** = 1–2 m.
- **Svjetlosna traka** (gore): upaljena polja pokazuju na koju stranu i koliko upravljati. Upaljena samo sredina = na smjeru.
- **◀ 12 cm**: 12 cm ste desno od linije, upravljajte lijevo. Zeleno ispod 5 cm, žuto ispod 15 cm, crveno iznad.
- **Karta**: dva prsta ili **+ / −** za povećanje (mjesto između prstiju ostaje pod njima), povlačenje za pomicanje; brzi potez pusti kartu da još malo klizi. **Parcela** prikazuje cijelu parcelu. Kad pomaknete kartu, pojavi se narančasti gumb **Prati**: vraća na traktor.
- **3D**: naginje kartu pa vidite daleko naprijed (ponovno za više, zatim **2D** za ravno). Ili povucite dva prsta gore ili dolje.
- **Kompas** (okrugli gumb, crvena igla = sjever): dodir za sjever gore, ponovni dodir da se karta okreće s traktorom. Okretanjem dva prsta kartu okrećete rukom.
- Desna ploča, kartica **Vožnja**: **Rad**, statistika, **Pomak**, **Poslovi...** te koja su parcela i linija u uporabi.
- Kartica **Parcela**: odabir parcele, snimanje međe (**Kut** i **Poništi** u načinu kutova), crtanje i uređivanje međe na karti.
- Kartica **Linije**: **Ravna** ili **Krivulja**, **A** i **B** te spremljene **Linije...**.
- Snimanje međe ili linije samo otvara svoju karticu; kad završi, vraćate se na **Vožnja**.
- **☰ Izbornik** (gore desno): **Evidencija**, **Postavke**, **Pomoć** i **O aplikaciji** (inačica, slobodna licenca, zasluge).
- **Izlaz iz aplikacije**: s **Početnim zaslonom** veza radi dalje u pozadini (uz obavijest). Povlačenjem aplikacije iz nedavnih aplikacija ili s **Prekini vezu** ona završava.
- **Okretanje tableta**: uspravno (portret) karta je gore, a ploča s istim karticama ispod nje; položeno (pejzaž) ploča je desno.

## Što prikazuje karta

Gumb **Legenda** (među gumbima karte desno) otvara malu karticu dolje lijevo s onim što je sada na karti; **✕** ili ponovni dodir gumba je zatvara. Svi simboli:

![Značenje crta i boja na karti (noćne boje; danju su tamnije)](map-lines.hr.png)

- **Zelena crta**: međa parcele.
- **Narančasta isprekidana crta**: crta uvrtina. Između nje i međe su uvrtine, gdje okrećete. Ide i oko prepreka.
- **Ljubičasta površina**: prepreka (bara, stabla, stup), s vlastitim narančastim isprekidanim pojasom uvrtina.
- **Plava crta s A i B**: linija koju ste snimili (prohod 0).
- **Debela žuta crta**: prohod koji sada vozite; svjetlosna traka i broj na vrhu vode vas na nju.
- **Tanke sive crte**: ostali prohodi, jednu širinu priključka jedan od drugoga.
- **Dvije tanke narančaste crte**: tehnološki trag, tragovi kotača prskalice.
- **Zelena površina**: obrađeno. **Crvena**: obrađeno dvaput (preklop).
- Uz nadzor sijačice: **žute trake** gdje je red sijačice upozoravao, **jarko crvene trake** gdje je red bio u alarmu (nije dobro posijano).
- **Bijela strelica**: traktor (**Postavke → Vozilo → Slika vozila na karti** nudi i druge: traktor odozgo, traktor s priključkom u stvarnoj širini, navigacijsku oznaku, točku, klasični mali crveni traktor). **Bijela točka** ispred nje je mjesto kamo vas svjetlosna traka usmjerava.
- **Okrugle oznake sa slovom**: oznake na parceli (kamen, mokro mjesto, stup...). Dodirnite oznaku da je vidite ili promijenite.
- Tijekom snimanja: međa koja se vozi je **svijetloplava** (kutovi kao svijetloplave točke); linija koja se vozi je **crvenonarančasta** od A.
- Tijekom uređivanja međe na karti: **žuti** kutovi za povlačenje i **+** na sredini svake stranice.

## Priključci

Svaki priključak spremite jednom, s nazivom, punom **širinom**, **preklopom** (prohodi su razmaknuti za širinu umanjenu za preklop), gdje radi iza i pokraj traktora te po želji vlastitom **širinom uvrtina** i **uobičajenim radom** (npr. *Sjetva*). **Postavke → Priključak** ih prikazuje: dodirom ga uređujete, **Koristi** ga stavlja na traktor, **+ Novi priključak** dodaje novi.

Na kartici **Vožnja** gumb ispod *Priključak* pokazuje onaj u uporabi (npr. **Sijačica 6 redova · 4.50 m ▾**). Dodirnite ga za promjenu. Ako je Rad uključen, aplikacija najprije pita. Svaki posao bilježi priključak, a novi posao počinje uobičajenim radom priključka.

## AutoSteer

Uz AutoSteer traktor sam upravlja po liniji: tablet izračuna koliko okrenuti kotače, a **ESP32 modul upravljanja** okreće volan motorom. Bez modula sve ostalo radi kao i prije.

AutoSteer je **skriven dok se ne otključa**: **Postavke → Općenito → Dodatne mogućnosti → Otključaj kodom...**. Do tada je posvuda isključen i tablet ne šalje poruke upravljanja. **Ponovno zaključaj AutoSteer** ga opet skriva (postavke ostaju).

### Što vam treba

- **Klasična ESP32** pločica (ESP32-WROOM-32 / DevKit; ne S2, S3, C3 ni C6).
- **Motor volana** (12 V, s reduktorom i nosačem za volan) i **upravljač motora**: Cytron MD10C ili MD13S (ili IBT-2).
- **Senzor kuta kotača**: potenciometar na prednjoj osovini, povezan s rukavcem kotača, i pločica **ADS1115** za očitanje.
- **Pretvarač 12 V → 5 V** (barem 1 A), osigurači (2 A za elektroniku, 15 A za motor), žice.
- Preporučeno: **prekidač upravljanja** nadohvat ruke te **enkoder** ili **senzor struje**, da modul primijeti kad preuzmete volan.

### Spajanje

![Kako se dijelovi spajaju na ESP32 (isti crtež je na GitHubu: docs/autosteer-wiring.hr.svg)](autosteer-wiring.hr.png)

- Sve mase zajedno; struja motora samo kroz upravljač, nikad kroz ESP32.
- TX prijemnika na GPIO16, RX prijemnika na GPIO17 (UART1 ili UART2 prijemnika, kako je postavljeno u u-centeru).
- Žice senzora dalje od žica motora.

### Firmware za ESP32

1. Na računalu instalirajte **Arduino IDE**, zatim u *Boards Manageru* **esp32 by Espressif** (inačica 2.0.x ili 3.x).
2. Otvorite `SourceCode/ESP32/AgOpenGPS_Steer/AgOpenGPS_Steer.ino` s GitHuba, pločica **ESP32 Dev Module**, i **Upload**.
3. Zamjenjuje običan Bluetooth most: isti ESP32 prenosi poziciju i korekcije te upravlja.

### Prvo pokretanje (traktor stoji, motor radi)

1. Uparite **AgOpenGPS-Steer** u Bluetooth postavkama Androida i odaberite ga u **Postavke → Prijemnik**.
2. Otključajte AutoSteer, zatim **Postavke → AutoSteer**: označite *Ugrađen je modul upravljanja (prikaži gumb AutoSteer)*. Povežite se: redak ispod pokazuje kut kotača.
3. Kotači ravno: **Kotači su sada ravno: postavi nulu senzora**.
4. Okrenite kotače rukom udesno: kut mora rasti u **plus**, inače označite *Obrni senzor kuta kotača*.
5. Na punom zakretu usporedite prikazani kut sa stvarnim; mijenjajte **Impulsa senzora po stupnju** dok se ne poklope (više impulsa = manji kut).
6. Postavite **Prekidač upravljanja na modulu** i **Ruka na volanu** prema onome što ste ugradili.

### Prva vožnja

1. Parcela otvorena, linija odabrana, RTK Fix, brzina hoda, ruke blizu volana.
2. Blizu linije pritisnite **AutoSteer: ISKLJ.**: gumb postaje plav (**AutoSteer: UKLJ.**) uz kratki zvuk.
3. Ako se volan okreće krivo (od linije), isključite i označite *Obrni smjer motora*.
4. Podešavanje: **Najmanji PWM** taman toliko da se motor pokrene, **Proporcionalno pojačanje** povećavajte dok volan ne prati brzo bez trešnje, **Najveći PWM** ograničava brzinu okretanja.
5. Najprije isprobajte sa **simulatorom** (Postavke → Simulator), da vidite kako se ponašaju gumbi i poruke.

AutoSteer se sam isključuje, uz dugi ton i poruku, kad: okrenete volan (ili se isključi prekidač upravljanja), izgubi se veza ili modul upravljanja, RTK Fix nestane na više od 3 s, previše ste daleko od linije, prebrzo, presporo 10 s, izvan parcele ili blizu prepreke. Ponovni dodir gumba ga isključuje.

- Uvijek ostanite na sjedalu s rukama blizu volana i pratite parcelu ispred sebe.

### Okretanje na uvrtinama

S međom parcele i uvrtinama (**Postavke → Uvrtine**) AutoSteer se može i sam okretati:

1. Pritisnite **Okret: isklj.** ispod gumba AutoSteer: pokazat će **Okret: desno ▶**. Ponovno za **◀ Okret: lijevo**, još jednom za isključivanje.
2. Odaberite u koji prohod: **Sljedeći prohod**, **2. prohod** ili **3. prohod** (preskakanje prohoda čini okret širim i lakšim).
3. Oko 20 m prije linije uvrtina okret se pojavi kao žuta isprekidana linija, a postaje puna dok ga traktor prati. Nakon svakog okreta sljedeći ide na drugu stranu.

Usporite za okret. Ako bi okret izašao s parcele, linija je crvena i AutoSteer staje na liniji uvrtina: proširite uvrtine, odaberite kasniji prohod ili podesite **polumjer okretanja** u **Postavke → AutoSteer**. AutoSteer staje i izvan međe parcele.

- Okret prati i vlastitu crtu uvrtina parcele (**Uvrtine...** po stranama ili uređena na karti), i bez širine u Postavkama.
- **Prepreke**: AutoSteer otpušta upravljanje kad se traktor približi prepreci (unutar njezinog pojasa uvrtina, barem pola priključka plus 2 m), uz poruku: zaobiđite je ručno. Okret koji bi prešao preko prepreke ne stane.
- Na liniji **Ruta** nema okreta (nema sljedećeg prohoda).

## Parcele

- **Parcela: ...** (na kartici **Parcela**) otvara popis parcela: otvorena na vrhu, zatim najbliže prve, svaka sa slikom na satelitskoj karti (kad je satelitska karta uključena), površinom, linijama, kulturom i udaljenošću.
- Dodirnite parcelu da je otvorite. Njezin gumb **⋮**: preimenuj, uredi među na karti, očisti obrađenu površinu, izvezi, obriši.
- Na dnu: **+ Nova parcela**, **Uvezi...** (GeoJSON, KML ili ISOXML), **Izvezi sve...** (međe, prepreke i linije u datoteku, kao sigurnosna kopija ili za drugi tablet) i **Zatvori parcelu**.

### Snimanje međe

Pritisnite **Snimi među**, zatim odaberite:

- **Vožnjom uz rub**: obiđite parcelu s podignutim priključkom i pritisnite **Završi među** unutar 30 m od početka.
- **Kutovima (ravne stranice)**: odvezite se do svakog kuta i pritisnite **Kut** (**Poništi** briše zadnji). Nakon zadnjeg kuta pritisnite **Završi među**. Nije potrebno vraćati se na početak.

Zatim odaberite što prati rub: sredina priključka ili njegov lijevi ili desni kraj. Bočni pomak priključka iz njegovih postavki je uračunat, pa s bočnom kosilicom rub prati kosilicu, a ne traktor.

### Crtanje međe na karti

Gdje satelitska karta prikazuje parcelu, među možete nacrtati bez vožnje:

1. Pritisnite **Snimi među** i odaberite **Crtanjem na karti (dodirnite kutove)**.
2. Pomaknite i povećajte kartu do parcele, pa redom dodirnite njezine kutove, oko parcele.
3. Pritisnite **Završi među**. Zadnji kut se sam spaja s prvim.

- **Poništi zadnju promjenu** vraća zadnji kut ili promjenu; **Odustani** odbacuje crtež.
- Satelitska slika može odstupati 1–3 m: za točan rub odvezite ga, ili provjerite nacrtani rub na parceli.

### Uređivanje međe na karti

Kad se međa parcele razlikuje od stvarne (katastarska čestica, uvezena datoteka, pogreška), ispravite je umjesto ponovne vožnje: pritisnite **Uredi među na karti**.

- **Povucite** žuti kut da ga pomaknete.
- Dodirnite **+** na sredini stranice za novi kut na tom mjestu.
- **Držite** kut mirno da ga obrišete.
- **Poništi zadnju promjenu**, zatim **Spremi među**, ili **Odustani** da ostane stara.
- Ako se stranice križaju, među nije moguće spremiti: pomaknite kut dok se ne prestanu križati.
### ISOXML (ISOBUS terminali, programi za gospodarstvo)

- **Izvoz**: odaberite **ISOXML (TASKDATA)**. Dobivate zip: raspakirajte ga i stavite mapu *TASKDATA* na USB stick za terminal. Sadrži međe, prepreke, ručno postavljene uvrtine i linije navođenja (AB, krivulja, kružna).
- **Uvoz**: odaberite *TASKDATA.XML* ili mapu TASKDATA zapakiranu u zip (potrebno kad su parcele u zasebnim datotekama). Parcele dolaze s preprekama, uvrtinama i linijama navođenja.

### Prepreke

Bare, skupine stabala, stupovi: označite ih kao prepreke (unutarnje međe). Ne računaju se u površinu parcele ni u preostali rad, upozorenje na rub računa njihov rub kao rub parcele, a uvrtine idu i oko njih.

1. Na kartici **Parcela** pritisnite **Prepreke...**.
2. **+ Nacrtaj na karti**: dodirnite kutove prepreke, zatim **Spremi prepreku**. Ili **+ Obiđi vožnjom**: obiđite je (ili označite kutove) i pritisnite **Završi među**.
3. Dodirnite prepreku na popisu da je uredite na karti; gumb **⋮** je briše.

- Prepreka mora biti unutar međe parcele.
- Uvezene GeoJSON i KML parcele donose svoje rupe (unutarnje međe) kao prepreke; izvoz ih čuva.

## Linije navođenja

1. Odaberite **Ravna** ili **Krivulja**.
2. Odvezite se na početak i pritisnite **A**.
3. Vozite uz rub (barem 5 m, što dulje to bolje) i pritisnite **B**.

Linija se sprema u otvorenu parcelu. Prohodi su s obje strane razmaknuti za radnu širinu. Plave oznake **A** i **B** pokazuju gdje je aktivna linija snimljena. **Linije...** prikazuje spremljene linije.

**Pomak**: **◀ / ▶** pomiču liniju za nekoliko cm, **Ovdje** je pomiče na trenutni položaj traktora, **Poništi pomak** je vraća.

### Ostale vrste linija

- **Kružna** (krugovi oko kružnog navodnjavanja): odaberite **Kružna**, pritisnite **A**, vozite barem 30 m tragom kotača navodnjavanja, pritisnite **B**. Aplikacija izračuna krug; prohodi su krugovi oko središta.
- **Ruta** (ponovna vožnja snimljene rute): odaberite **Ruta**, pritisnite **A**, vozite rutu sa svim okretima, pritisnite **B**. Navodi se samo sama ruta, bez usporednih prohoda.
- **Linija uz među**: linija napravljena iz međe otvorene parcele, pola prohoda unutar ruba, bez vožnje. Odaberite **jednu stranu** (npr. *Južna strana, 300 m*): linija prati taj rub, i zavoje, a prohodi idu usporedno s njim. Ili **U krug**: krug oko cijele parcele, prohodi idu u krug prema unutra.
- **Kontura**: linija nije potrebna. Pritisnite **Kontura: ISKLJ.** da je uključite, vozite prvi prohod s uključenim Radom. Kad se okrenete (ili se Rad isključi na uvrtinama), navođenje prati taj prohod jednu širinu dalje, i tako sa svakim novim prohodom. Odabir linije isključuje konturu.

### Tehnološki tragovi

Za prskalicu sijačica ostavlja tragove kotača svakih nekoliko prohoda. Postavljaju se za svaku liniju: **Linije...**, gumb **⋮** linije, **Tehnološki tragovi...**.

1. Upišite **širinu prskalice**: aplikacija izračuna *trag svakih ... prohoda* i prvi trag (pola širine prskalice od ruba parcele, kad linija ide uz rub).
2. Promijenite prvi prohod ako je linija negdje drugdje, zatim **Spremi**.

- Prohodi s tragom pokazuju dva traga kotača prskalice narančasto; razmak kotača je u **Postavke → Tehnološki tragovi**.
- Dok vozite prohod s tragom, podaci o liniji pokazuju **PROHOD S TRAGOM**: uključite upravljanje tragovima na sijačici.

## Obrađena površina

Pritisnite **Rad: UKLJ.** dok priključak radi i **Rad: ISKLJ.** na uvrtinama. Obrađeno tlo na karti postaje zeleno (preklop crveno). Ispod gumba: **obrađeno**, **preostalo**, **% gotovo** i **preklop** u hektarima. Sprema se za svaku parcelu. S međom pokazuje i **otprilike koliko će trajati** ostatak, prema tempu trenutnog posla (ili, u prvim minutama, prema brzini i širini).

## Oznake na parceli

Na kartici **Vožnja** pritisnite **📍 Označi mjesto** i odaberite **Kamen**, **Mokro mjesto**, **Stup**, **Drenaža** ili **Ostalo**: označava se mjesto gdje je traktor sada, kao okrugla oznaka sa slovom na karti. Dodirnite oznaku za promjenu, bilješku (npr. *velik kamen, držati 2 m razmaka*) ili brisanje. Kad se približavate oznaci, oglasi se zvuk i zaslon pokaže što je i koliko je daleko (oko 15 m ispred). Oznake pripadaju parceli i nalaze se u sigurnosnoj kopiji.

## Uvrtine

**Postavke → Uvrtine**: unesite **širinu uvrtina** (npr. dvije širine priključka). Isprekidana linija na karti označava pojas uvrtina uz među; upozorenje *Uvrtine ispred* oglasi se prije nego što ih dosegnete.

Uz *Rad se isključuje na uvrtinama i ponovno uključuje u glavnom dijelu*, Rad se isključuje kad priključak uđe u uvrtine i ponovno uključuje kad se vrati u glavni dio (gumb u međuvremenu pokazuje **Rad: uvrtine**). To vrijedi samo nakon što ste sami uključili Rad; ručno isključivanje zaustavlja automatiku.

### Koliko široko?

Uvrtine moraju biti široke **cijeli broj prohoda** (prohod = širina priključka minus preklop), inače ostane uska traka. Uzmite dovoljno prohoda za udoban okret: obično **2 prohoda** s kratkim nošenim priključkom, **3** s dugim ili vučenim. Za prskalicu jedna puna širina prskalice.

![Primjer: sijačica 3 m, 3 prohoda = 9 m](headland-width.hr.png)

*Primjer:* sijačica od 3 m, a traktoru treba oko 10 m za okret. 2 prohoda (6 m) su preusko, 3 prohoda (**9 m**) su udobno. Najprije obradite glavni dio, zatim odvezite 3 kruga uvrtina, krug 1 uz rub.

### Uvrtine po parceli

Na kartici **Parcela**, **Uvrtine...** postavlja uvrtine otvorene parcele:

- **Širina po stranama**: svaka strana parcele (npr. *Sjeverna strana, 210 m*) dobiva svoju širinu: široko na krajevima gdje okrećete, usko ili 0 uz duge strane.
- **Uredi crtu uvrtina na karti**: povucite njezine kutove do mjesta gdje uvrtine trebaju završiti. Kut povučen blizu ruba parcele ili preko njega prilijepi se uz rub (na tom mjestu nema uvrtina); ne može izaći iz parcele.
- **Natrag na istu širinu svuda** uklanja vlastitu crtu parcele i ponovno koristi širinu iz Postavki.

Prepreke zadržavaju pojas uvrtina širine iz Postavki. Vlastita crta parcele uklanja se kad nova međa više ne stane oko nje.

### Primjer: uvrtine samo na dva uska kraja

![Parcela 300 × 90 m: uvrtine 9 m na zapadnom i istočnom kraju, bez uvrtina uz duge strane](headland-ends.hr.png)

Duga parcela, 300 m istok-zapad i 90 m sjever-jug, sijačica od 3 m. Vozite istok-zapad i okrećete na dva uska kraja.

1. Snimite A-B liniju uz dugu južnu stranu, da prohodi idu po dužini.
2. **Uvrtine...** → **Širina po stranama**. Popis pokazuje *Sjeverna strana, 300 m*, *Istočna strana, 90 m*, *Južna strana, 300 m*, *Zapadna strana, 90 m*.
3. Upišite **9** za dvije kratke strane (istočnu i zapadnu), **0** za dvije duge (sjevernu i južnu). **Spremi**.
4. Isprekidana crta sada prelazi parcelu samo 9 m od svakog kraja. Uz *Rad se isključuje na uvrtinama*, Rad se isključi kad dođete do kraja i ponovno uključi nakon okreta.
5. Na kraju odvezite 3 kruga na svakom kraju da obradite uvrtine.

Ako je kraj kriv, može se pokazati kao dvije ili tri kratke strane: svakoj upišite 9. Ili koristite **Uredi crtu uvrtina na karti**.

## Dnevnik poslova

Posao počinje s **Rad: UKLJ.** na parceli i bilježi datum, početak i kraj, radno vrijeme, obrađene hektare, prijeđeni put i prosječnu brzinu. Promjena parcele ili prekid veze ga završava. **Poslovi...** (ispod statistike) prikazuje poslove: **Izvoz...** ih sprema kao **CSV** (Excel), **PDF** (za ispis, s kartom svakog posla), tragove kao **KML** ili **GeoJSON**, **JSON** (svi podaci, za druge programe) ili **ISOXML zadatke** (svaki posao kao završen zadatak na svojoj parceli, za programe za gospodarstvo: vremena, proizvodi, a doze, površina i bilješka kao komentari). **Završi posao** zatvara trenutni.

Kad posao počne, aplikacija pita **što radite** (sjetva, prskanje...): dodirnite jedno, **Drugo...** za vlastiti unos ili **Preskoči**. Dodirom posla u **Poslovi...** mijenjate **vrstu rada**, pišete **bilješku** (sjeme, količina, vrijeme, problemi) ili ga **brišete**. Vrsta rada i bilješka nalaze se u svakom izvozu.

Dok je Rad uključen, aplikacija snima i **trag**: kuda ste vozili, s vremenom početka i kraja svakog dijela između stanki. **Izvoz...** nudi **PDF** s kartom svakog posla (parcela i obrađeni pojas), **Trag: KML** (otvara se u Google Earthu) i **Trag: GeoJSON** (QGIS i programi za gospodarstvo). Brisanjem posla briše se i njegov trag.

## Evidencija

**Evidencija** (gornja traka) prikazuje sve što aplikacija čuva:

- **Parcele**: svaka parcela s površinom, kulturom, linijama i zadnjim poslom. Dodirom vidite malu kartu, **kulturu** i **sortu** ove sezone te svoje **bilješke** (tlo, odvodnja, zakup). **Otvori** vas vodi na nju na zaslonu za vožnju; tu su i **Izvezi** i **Obriši**.
- **Poslovi**: svi poslovi, s odabirom parcele, godine i vrste rada te zbrojevima. Dodirom posla vidite ga na karti, uređujete ili izvozite. **Izvezi** sprema upravo prikazane poslove.
- **Sezona**: svaka parcela prema svakoj vrsti rada te godine, s hektarima, % parcele i zadnjim datumom. Vidi se i što *nije obavljeno*.
- **Zaštita i gnojidba**: evidencija primijenjenih proizvoda sa zbrojem po proizvodu. Proizvode dodajete u poslu (**Uredi...**): proizvod, doza po hektaru, jedinica i protiv čega je primijenjen te voda za prskanje. Površina i ukupna količina dolaze iz posla. **Izvezi PDF** za ispis evidencije, **Izvezi CSV** za Excel.
- **Linije**: sve A-B linije po parcelama. Dodirom je koristite, preimenujete ili brišete.
- **Podaci**: **Spremi sve** i **Vrati...** te koliko prostora zauzima svaki dio.

## Nadzor sijačice

S **SeedControl** nadzorom na sijačici, zaslon za vožnju pokazuje **jedno svjetlo po redu**, na dnu karte. Sijačica se povezuje preko Bluetooth LE, uz prijemnik; oboje radi istovremeno.

1. **Postavke → Nadzor sijačice**: označite *Prikaži redove sijačice*, zatim pritisnite **Pronađi sijačicu...** i dodirnite svoju sijačicu (npr. *SeedControl-1A2B*). Android prvi put traži Bluetooth dopuštenje (uređaji u blizini).
2. Sijačica se pamti i sama se ponovno povezuje, i nakon što je bila isključena.

Svjetla, jedno po redu, brojana slijeva kako se vidi sa sjedala u vožnji naprijed: red 1 je lijevi red, kao u nadzoru sijačice.

- **Zeleno**: red dobro sije.
- **Žuto**: upozorenje. Red i dalje sije, ali ne dobro: provjerite ga na sljedećim uvrtinama.
- **Crveno**: alarm. Red ne sije kako treba: zaustavite se i provjerite ga.
- **Sivo s brojem**: sijačica ne radi (podignuta ili stoji), ništa za provjeru.
- **Sivo s crticom** i *nema veze*: 3 s nema poruke od sijačice. To nikad ne znači "sve u redu": provjerite je li nadzor sijačice uključen i u dometu Bluetootha.

Ispod žutog ili crvenog svjetla razlog:

- *nema sjemena*: senzor ne vidi sjeme iako se sijačica kreće. Obično je spremnik prazan ili se disk za sjeme ne okreće.
- *začepljeno*: senzor je prekriven: začepljena sjemenska cijev ili prljavština ili prašina na senzoru.
- *promašaji*: previše praznih mjesta u redu (gdje bi trebalo biti sjeme). Provjerite disk, vakuum (ako ga sijačica ima) i brzinu.
- *dvostruko*: previše dvostrukih sjemenki (dvije na istom mjestu). Provjerite disk i postavku koja uklanja višak sjemenki.

Natpis iznad svjetala kaže što je povezano: *Sijačica* ili *Žitna sijačica* (tada je svako svjetlo jedna sekcija), *Sijačica: simulacija* **žutom bojom** kad sijačica izvodi vlastiti test (nema prave sjetve ni zvuka alarma; statistika je ipak broji, korisno za probu u dvorištu) ili *Sijačica: nema veze*.

Kad red postane crven tijekom sjetve, oglasi se kratki zvuk i zaslon pokaže koji red. Isključuje se u **Postavke → Zvučna upozorenja**. Žitna sijačica sa sekcijama na isti način pokazuje jedno svjetlo po sekciji.

### Postavke sijačice s tableta

S novijim SeedControl firmwareom postavke sijačice mijenjaju se s kartice **Sijačica**:

- **Mikrogranulat: UKLJ./ISKLJ.** i **Točkasto doziranje: UKLJ./ISKLJ.**: jednim dodirom.
- **Postavke sijačice...**: razmak sjemena i razmak redova (u cm), alarm „nema sjemena”, upozorenje za prazna / dvostruka mjesta, najmanja brzina i dozator mikrogranulata (količina, točkasto doziranje, dozator svakog reda).
- **Spremi na sijačicu** šalje samo ono što ste promijenili. Sijačica provjerava svaku vrijednost; ako je jedna izvan raspona, ništa ne mijenja i prozor kaže zašto. Spremljene vrijednosti odmah vrijede.
- Promjene napravljene na web stranici sijačice vide se za nekoliko sekundi.
- Ciljni broj zrna/ha u statistici računa se iz razmaka sjemena i redova sijačice (10000 ÷ (razmak sjemena × razmak redova)), osim ako ste cilj upisali u Postavkama.
- Sa starijim firmwareom kartica to kaže; za ovo ažurirajte SeedControl.

### Podaci sijačice na karti

- Traka sa svjetlima u gornjem retku pokazuje prosjeke sijačice: zrna/ha, pojedinačno posijano i površinu dionice.
- Dok se traka prikazuje, karta crta traktor malo više, pa je traka iza njega i nikad ga ne prekriva.
- Ispod svakog svjetla: zrna/ha u tisućama (*20.6k*) i razmak, ili razlog narančasto kad red upozorava ili je u alarmu.
- **Redovi se crtaju na karti**: dok je Rad uključen, obrađena traka crta se red po red u boji koju je red tada imao. Zeleni redovi izgledaju kao obično obrađeno tlo; **žuta** traka znači da je taj red ondje upozoravao, **jarko crvena** da je bio u alarmu. Poslije točno vidite gdje nedostaje sjemena. Boje se čuvaju s obrađenom površinom parcele.
- Širina priključka dijeli se jednako na redove, zato kao priključak odaberite sijačicu (njezinu stvarnu radnu širinu).

### Rad prati sijačicu

Označite **Postavke → Nadzor sijačice → Rad prati sijačicu**: Rad se uključuje dok je sijačica **spuštena i u pokretu**, a isključuje kad je podignuta (uvrtine, cesta) ili stoji. Gumb Rad pokazuje *AUTO · prema sijačici*.

- Ručni dodir gumba Rad zaustavlja AUTO (*ručno dok se sijačica ne podigne*) dok se sijačica ne podigne i ponovno spusti.
- Bez poruke sa sijačice 3 s Rad ostaje kakav jest (*AUTO · nema signala sijačice*): izgubljena veza ga nikad ne prebacuje.

### Statistika sjetve

Dodirnite svjetla redova (ili **Statistika ▸**): u bočnoj ploči otvara se kartica **Sijačica**, uz Vožnja, Parcela i Linije, pa karta i svjetlosna traka ostaju slobodne. Ponovni dodir svjetala (ili kartica **Vožnja**) vraća natrag. Kartica Sijačica postoji samo kad je nadzor sijačice uključen.

- **Zrna/ha**: prosjek svih redova, i cilj ako ste ga postavili.
- **Pojedinačno posijano**: udio zrna posijanih jedno po jedno (100 % manje prazna i dvostruka mjesta).
- **Posijano (dionica)**: površina posijana otkad ste zadnji put pritisnuli **Poništi dionicu**, i ukupni brojač sijačice.
- **Učinak**: hektara na sat pri trenutnoj brzini.
- Ispod, redak za svaki red: razmak, zrna/ha, prazna i dvostruka mjesta.

Brojke su prosjeci zadnjih 100 m svakog reda, pa su mirne. **Narančasto** znači da je red više od 10 % od cilja (ili od ostalih redova kad cilja nema), ili ima više od 5 % praznih ili dvostrukih mjesta.

Jednom postavite u **Postavke → Nadzor sijačice**:

- **Razmak redova** u cm (za žitnu sijačicu: širina sekcije). Prazno = vrijednost sa sijačice, inače 70 cm.
- **Ciljni broj zrna po hektaru**, neobavezno.

### Zaslon sijačice (bez karte)

Kad želite pratiti samo sijačicu, npr. na traktoru bez GPS prijemnika: **☰ Izbornik → Zaslon sijačice (bez karte)** ili **Postavke → Nadzor sijačice → Otvori zaslon sijačice**.

- Velika kartica za svaki red s bojom, razlogom, zrna/ha, razmakom, praznim i dvostrukim mjestima.
- Ispod: prosjek zrna/ha, pojedinačno posijano, brzina i površina dionice.
- Brzina, put i površina dolaze sa senzora sijačice, pa **prijemnik nije potreban**.
- Isti zvuk alarma i poruka kao na zaslonu za vožnju.
- **Karta** vodi na zaslon za vožnju, **Poništi dionicu** kreće površinu dionice ponovno od 0.
- Označite **Otvori aplikaciju sa zaslonom sijačice** da se aplikacija svaki put otvori na ovom zaslonu.

## Zvučna upozorenja

**Postavke → Zvučna upozorenja**: rub parcele ispred, izlazak s parcele, RTK Fix izgubljen i ponovno tu, korekcije prestale, veza izgubljena, izvan linije. Svako se oglasi jednom po događaju, i kad je tablet utišan. **Probni zvuk** provjerava glasnoću.

### Upravljanje po zvuku

**Postavke → Zvučna upozorenja → Zvučno navođenje**: kratki zvučni signali koji su sve brži što ste dalje od linije, pa možete gledati parcelu umjesto zaslona.

- **Visok ton**: skrenite desno. **Nizak ton**: skrenite lijevo.
- Tiho unutar postavljene udaljenosti od linije (npr. 10 cm) i kad ste daleko (promjena prohoda, okretanje).
- Samo uz RTK Fix i u vožnji. Glasnoća je glasnoća medija na tabletu.

## Satelitska karta

**Postavke → Karta**. Kvadrati karte preuzimaju se jednom i čuvaju na tabletu. **Preuzmi kartu za otvorenu parcelu** unaprijed preuzima cijelu parcelu (najbolje preko Wi-Fi mreže), pa karta radi i bez interneta.

## Sigurnosna kopija

**Postavke → Sigurnosna kopija → Spremi kopiju** (ili **Evidencija → Podaci → Spremi sve**) sprema jednu datoteku sa svime: postavke, parcele, linije, poslovi s proizvodima i bilješkama, tragovi i obrađene površine. **Vrati** na drugom tabletu zamjenjuje sve na njemu, pa poslovi ostaju povezani s parcelama. Starije kopije (postavke i parcele) i dalje rade. Datoteka sadrži NTRIP lozinku: čuvajte je privatno.

### Automatska sigurnosna kopija

**Postavke → Sigurnosna kopija → Automatska sigurnosna kopija**: aplikacija sama sprema kopiju svaki dan i nakon svakog posla.

1. Uključite je i odaberite mapu na tabletu (npr. napravite *Documents/Centriranje*).
2. Odmah se napravi prva kopija; ispod piše kada je bila zadnja.

- Mapa je izvan aplikacije, pa kopije ostaju i ako se aplikacija deinstalira.
- Čuva se 10 najnovijih automatskih kopija; vaše vlastite datoteke u mapi se ne diraju.
- Vraćanje: **Vrati** i odaberite najnoviju datoteku *Centriranje auto ...*.

## Simulator

**Postavke → Simulator → Koristi simulator**, zatim se vratite: virtualni traktor s RTK fiksom kreće na otvorenoj parceli. **− / +** za brzinu, **< | >** za upravljanje, **Auto** za praćenje linije, **Na parcelu** za skok na parcelu.

## Kad nešto ne radi

- **Nema pozicije / Bluetooth: povezano, ali nema podataka**: prijemnik je isključen ili nije spojen na ESP32/Pi, ili se brzina prijenosa razlikuje.
- **RTK FLOAT / NEMA RTK**: nema korekcija. Provjerite internet i NTRIP postavke; gornja traka prikazuje stanje NTRIP-a.
- **Karta ostaje prazna**: nije bilo interneta kad se područje prvi put prikazalo. Preuzmite kartu parcele preko Wi-Fi mreže.
- **Linije su stalno pomaknute za isti iznos**: provjerite položaj antene u **Postavke → Vozilo** ili koristite **Ovdje**.
