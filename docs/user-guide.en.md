# Centriranje – User guide

Centriranje is GPS guidance for tractors on an Android tablet. It works with AgOpenGPS modules, bridges and AgIO.

### Moving from the old app

Up to version 0.14 the app was called *AgOpenGPS*. Centriranje installs as a new app next to it, so your data has to be moved once:

1. In the old app: **☰ Menu → Records → Data**, make a backup.
2. In Centriranje: **☰ Menu → Records → Data**, restore that backup.
3. Check your fields and lines, then uninstall the old app.

## What you need

- An Android tablet (Android 8 or newer) with Bluetooth.
- An RTK receiver (e.g. u-blox F9P) connected over Bluetooth through an **ESP32** or a **Raspberry Pi**.
- For RTK: corrections from an NTRIP caster (e.g. your own base station), and mobile internet on the tablet.
- To try the app without a tractor, use the **simulator**.

## First setup

1. Pair the ESP32 or Pi in Android's Bluetooth settings (**Settings → Receiver → Pair...** opens them).
2. Open **☰ Menu → Settings**. The sections are listed on the left; tap one to see it:
   - **Language**: System, English or Hrvatski. **Colours**: *Night* (dark), *Day* (light, for bright sun) or *Automatic* (day colours from a little before sunrise to a little after sunset, at the tractor's position).
   - **Receiver**: pick the paired device. *Connect automatically* connects at every start.
   - **Implement**: save each implement once (see *Implements* below).
   - **Vehicle**: where the antenna sits, measured from the middle of the rear axle (left and behind are negative). Leave 0 if unsure.
   - **NTRIP**: caster host, port, mountpoint, user and password, and tick *Send NTRIP corrections*.
3. Go **Back** and press **Connect**.

## The driving screen

- **Badge** (top left): **RTK Fix** green = centimetre accuracy, **RTK Float** orange = about 30 cm, **GPS** = 1–2 m.
- **Lightbar** (top): the lit segments show which way and how much to steer. Only the centre lit = on course.
- **◀ 12 cm**: you are 12 cm right of the line, steer left. Green under 5 cm, yellow under 15 cm, red above.
- **Map**: pinch or **+ / −** to zoom (the spot between your fingers stays under them), drag to look around; a quick flick lets the map glide on. **Field** shows the whole field. After you moved the map, an orange **Follow** button appears: it returns to the tractor.
- **3D**: tilts the map so you see far ahead (press again for more, then **2D** for flat). Or slide two fingers up or down.
- **Compass** (round button, red needle = north): tap for north up, tap again to turn with the tractor. Twisting two fingers turns the map by hand.
- Right panel, tab **Drive**: **Work**, the statistics, **Nudge**, **Jobs...**, and which field and line are in use.
- Tab **Field**: choose the field, record its boundary (**Corner** and **Undo** in corner mode), draw or edit it on the map.
- Tab **Lines**: **Straight** or **Curve**, **A** and **B**, and the saved **Lines...**.
- Recording a boundary or a line opens its tab by itself; when it is done, you are back on **Drive**.
- **☰ Menu** (top right): **Records**, **Settings**, **Help** and **About** (version, the free licence, credits).
- **Leaving the app**: with **Home** the connection keeps running in the background (with a notification). Swiping the app away from the recent apps, or **Disconnect**, ends it.
- **Turning the tablet**: held upright (portrait), the map is on top and the panel with the same tabs below it; held sideways (landscape), the panel is at the right.

## What the map shows

The **Legend** button (in the map buttons on the right) opens a small card at the bottom left with what is on the map right now; **✕** or the button again closes it. All symbols:

![What the lines and colours on the map mean (night colours; by day they are darker)](map-lines.en.png)

- **Green line**: the field boundary.
- **Orange dashed line**: the headland line. Between it and the boundary is the headland, where you turn. It also runs round obstacles.
- **Purple area**: an obstacle (pond, trees, pole), with its own orange dashed headland ring.
- **Blue line with A and B**: the line you recorded (pass 0).
- **Thick yellow line**: the pass you are driving now; the lightbar and the number at the top guide you onto it.
- **Thin grey lines**: the other passes, one implement width apart.
- **Two thin orange lines**: a tramline, the sprayer's wheel tracks.
- **Green area**: worked ground. **Red**: worked twice (overlap).
- With a planter monitor: **yellow strips** where a planter row warned, **strong red strips** where a row was in alarm (not sown properly).
- **White arrow**: the tractor (**Settings → Vehicle → Vehicle picture** offers others: a tractor from above, a tractor with its implement at true width, a navigation chevron, a dot, a classic small red tractor). The **white dot** ahead of it is where the lightbar steers you.
- **Round pins with a letter**: field markers (stone, wet spot, pole...). Tap one to see or change it.
- While recording: the boundary being driven is **light blue** (corners as light blue dots); a line being driven is **red-orange** from A.
- While editing a boundary on the map: **yellow** corners to drag and **+** in the middle of each edge.

## Implements

Save every implement once, with its name, full **width**, **overlap** (passes are width minus overlap apart), where it works behind and beside the tractor, and if you like its own **headland width** and **usual work** (e.g. *Sowing*). **Settings → Implement** lists them: tap one to edit it, **Use** to put it on the tractor, **+ New implement** to add one.

On the **Drive** tab, the button under *Implement* shows the one in use (e.g. **Planter 6 rows · 4.50 m ▾**). Tap it to switch to another. If Work is on, the app asks first. Each job records the implement, and a new job starts with the implement's usual work.

## AutoSteer

With AutoSteer the tractor steers itself along the line: the tablet works out how far to turn the wheels, and an **ESP32 steer module** turns the steering wheel with a motor. Without the module everything else works as before.

AutoSteer is **hidden until unlocked**: **Settings → General → Extra features → Unlock with a code...**. Until then it is switched off everywhere and the tablet sends no steering messages. **Lock AutoSteer again** hides it again (its settings are kept).

### What you need

- A **classic ESP32** board (ESP32-WROOM-32 / DevKit; not S2, S3, C3 or C6).
- A **steering wheel motor** (12 V, with gear and wheel adapter) and a **motor driver**: Cytron MD10C or MD13S (or IBT-2).
- A **wheel angle sensor**: a potentiometer on the front axle, linked to a steering knuckle, and an **ADS1115** board to read it.
- A **12 V → 5 V converter** (at least 1 A), fuses (2 A for the electronics, 15 A for the motor), wires.
- Strongly recommended: a **steer switch** in reach, and an **encoder** or **current sensor** so the module notices you taking the wheel.

### Wiring

![How the parts connect to the ESP32 (the same drawing is on GitHub: docs/autosteer-wiring.svg)](autosteer-wiring.en.png)

- All grounds together; the motor current only through the driver, never through the ESP32.
- Receiver TX to GPIO16, receiver RX to GPIO17 (UART1 or UART2 of the receiver, as set up in u-center).
- Sensor wires away from the motor wires.

### The ESP32 firmware

1. On a computer, install the **Arduino IDE**, then in *Boards Manager* **esp32 by Espressif** (version 2.0.x or 3.x).
2. Open `SourceCode/ESP32/AgOpenGPS_Steer/AgOpenGPS_Steer.ino` from GitHub, board **ESP32 Dev Module**, and **Upload**.
3. It replaces the plain Bluetooth bridge: the same ESP32 passes position and corrections, and steers.

### First start (tractor standing, engine running)

1. Pair **AgOpenGPS-Steer** in Android's Bluetooth settings and choose it in **Settings → Receiver**.
2. Unlock AutoSteer, then **Settings → AutoSteer**: tick *A steer module is fitted (show the AutoSteer button)*. Connect: the live line shows the wheel angle.
3. Wheels straight: **Wheels are straight now: set sensor zero**.
4. Turn the wheels right by hand: the angle must go **positive**, else tick *Invert the wheel angle sensor*.
5. At full lock compare the shown angle with the real one; change **Sensor counts per degree** until they match (more counts = smaller angle).
6. Set **Steer switch on the module** and **Hand on the wheel** to what you fitted.

### First drive

1. Field open, line chosen, RTK Fix, walking speed, hands near the wheel.
2. Press **AutoSteer: OFF** near the line: it turns blue (**AutoSteer: ON**) with a short beep.
3. If the wheel turns the wrong way (away from the line), switch off and tick *Invert the motor direction*.
4. Tune: **Minimum PWM** just enough that the motor moves at all, **Proportional gain** up until the wheel follows briskly without shaking, **Maximum PWM** to limit how fast it turns.
5. Try it first with the **simulator** (Settings → Simulator) to see how the buttons and messages behave.

AutoSteer switches itself off, with a long tone and a message, when: you turn the steering wheel (or the steer switch goes off), the connection or the steer module is lost, RTK Fix is lost for more than 3 s, you are too far from the line, too fast, too slow for 10 s, outside the field, or close to an obstacle. Press the button again to switch it off yourself.

- Always stay in the seat with your hands near the wheel and watch the field ahead.

### Turning at the headland

With a field boundary and a headland (**Settings → Headland**), AutoSteer can also turn by itself:

1. Press **U-turn: off** under the AutoSteer button: it shows **U-turn: right ▶**. Press again for **◀ U-turn: left**, once more for off.
2. Choose where to turn into: **Next pass**, **2nd pass** or **3rd pass** (skipping passes makes the turn wider and easier).
3. About 20 m before the headland line the turn appears as a dashed yellow line, and turns solid while the tractor follows it. After each turn the next one goes the other way.

Slow down for the turn. If the turn would leave the field the line is red and AutoSteer stops at the headland line: make the headland wider, choose a later pass, or set the **turning radius** in **Settings → AutoSteer**. AutoSteer also stops outside the field boundary.

- The turn follows the field's own headland line too (**Headland...** per side or edited on the map), also with no width in Settings.
- **Obstacles**: AutoSteer lets go when the tractor comes close to an obstacle (within its headland ring, at least half the implement plus 2 m), with a message: steer round it by hand. A turn that would cross an obstacle counts as not fitting.
- On a **Route** line there is no turn (there is no next pass).

## Fields

- **Field: ...** (on the **Field** tab) opens the list of fields: the open one on top, then the nearest first, each with a picture of it on the satellite map (with the satellite map on), its area, lines, crop and distance.
- Tap a field to open it. Its **⋮** button: rename, edit the boundary on the map, clear the worked area, export, delete.
- At the bottom: **+ New field**, **Import...** (GeoJSON, KML or ISOXML), **Export all...** (boundaries, obstacles and lines to a file, as a backup or for another tablet) and **Close field**.

### Recording the boundary

Press **Record boundary**, then choose:

- **Drive along the edge**: drive round the field with the implement up and press **Finish boundary** within 30 m of the start.
- **Corners (straight sides)**: drive to each corner and press **Corner** (**Undo** removes the last). After the last corner press **Finish boundary**. No need to drive back to the start.

Then choose what follows the edge: the middle of the implement, or its left or right end. The implement's side offset from its settings is included, so with a side mower the edge follows the mower, not the tractor.

### Drawing the boundary on the map

Where the satellite map shows the field, you can draw the boundary without driving:

1. Press **Record boundary** and choose **Draw on the map (tap the corners)**.
2. Move and zoom the map to the field, then tap its corners one by one, round the field.
3. Press **Finish boundary**. The last corner joins the first by itself.

- **Undo last change** takes back the last corner or change; **Cancel** throws the drawing away.
- The satellite picture can be off by 1–3 m: for an exact edge, drive it, or check the drawn edge in the field.

### Editing a boundary on the map

When a field's boundary differs from reality (a cadastre parcel, an imported file, a mistake), fix it instead of driving again: press **Edit boundary on the map**.

- **Drag** a yellow corner to move it.
- Tap a **+** in the middle of an edge to add a corner there.
- **Hold** a corner still to delete it.
- **Undo last change**, then **Save boundary**, or **Cancel** to keep the old one.
- If the edges cross, the boundary can't be saved: move a corner until they don't.
### ISOXML (ISOBUS terminals, farm software)

- **Export**: choose **ISOXML (TASKDATA)**. You get a zip: unzip it and put the *TASKDATA* folder on the USB stick for the terminal. It holds the boundaries, obstacles, a headland set by hand and the guidance lines (AB, curve, pivot).
- **Import**: pick *TASKDATA.XML*, or the TASKDATA folder packed as a zip (needed when the fields are in separate files). Fields come with their obstacles, headland and guidance lines.

### Obstacles

Ponds, groups of trees, poles: mark them as obstacles (inner boundaries). They are left out of the field's area and the work left to do, the edge warning counts their edge like the field edge, and the headland runs round them too.

1. On the **Field** tab press **Obstacles...**.
2. **+ Draw on the map**: tap the obstacle's corners, then **Save obstacle**. Or **+ Drive round it**: drive round it (or mark its corners) and press **Finish boundary**.
3. Tap an obstacle in the list to edit it on the map; its **⋮** button deletes it.

- An obstacle must lie inside the field boundary.
- Imported GeoJSON and KML fields bring their holes (inner boundaries) as obstacles; exports keep them.

## Guidance lines

1. Choose **Straight** or **Curve**.
2. Drive to the start and press **A**.
3. Drive along the edge (at least 5 m, the longer the better) and press **B**.

The line is saved in the open field. Passes lie one working width apart on both sides. The blue **A** and **B** markers show where the active line was recorded. **Lines...** lists the saved lines.

**Nudge**: **◀ / ▶** move the line a few cm, **Snap** moves it to where the tractor is now, **Reset nudge** puts it back.

### Other line types

- **Pivot** (circles round a centre-pivot): choose **Pivot**, press **A**, drive at least 30 m along the pivot's wheel track, press **B**. The app fits the circle; the passes are rings round the centre.
- **Route** (drive a recorded route again): choose **Route**, press **A**, drive the route with all its turns, press **B**. Only the route itself is guided, no parallel passes.
- **Line along the boundary**: a line made from the open field's boundary, half a pass inside the edge, without driving it. Choose **one side** (e.g. *South side, 300 m*): the line follows that edge, curves included, and the passes run parallel to it. Or **Round and round**: a loop round the whole field, the passes go round inwards.
- **Contour**: no line needed. Press **Contour: OFF** to switch it on, drive the first pass with Work on. When you turn round (or Work goes off at the headland), guidance follows that pass one width over, and so on with each new pass. Choosing a line switches contour off.

### Tramlines

For the sprayer, the seed drill leaves wheel tracks every few passes. Set them per line: **Lines...**, the line's **⋮**, **Tramlines...**.

1. Type the **sprayer width**: the app works out *a tramline every ... passes* and the first one (half a sprayer width in from the field edge, when the line runs along the edge).
2. Change the first pass if your line is somewhere else, then **Save**.

- Tramline passes show the sprayer's two wheel tracks in orange; the wheel spacing is in **Settings → Tramlines**.
- While you drive a tramline pass, the line info shows **TRAMLINE PASS**: switch the drill's tramline control on.

## Worked area

Press **Work: ON** when the implement works and **Work: OFF** at the headland. The worked ground turns green on the map (overlap red). Below the button: **worked**, **left**, **% done** and **overlap** in hectares. It is saved per field. With a boundary, it also shows **about how long** the rest will take, from the pace of the current job (or, in its first minutes, from the speed and width).

## Field markers

On the **Drive** tab press **📍 Mark a spot** and choose **Stone**, **Wet spot**, **Pole**, **Drain** or **Other**: the spot where the tractor is now is marked, as a round pin with a letter on the map. Tap a pin to change it, add a note (e.g. *big stone, keep 2 m away*) or delete it. Coming towards a marker, a sound plays and the screen says what it is and how far (about 15 m ahead). Markers belong to the field and are in the backup.

## Headland

**Settings → Headland**: set the **headland width** (e.g. two implement widths). A dashed line on the map marks the headland strip along the boundary; the *Headland ahead* alert sounds before you reach it.

With *Work off in the headland, on again in the main part*, Work switches off when the implement enters the headland and on again when it is back in the main part (the button shows **Work: headland** meanwhile). This happens only after you switched Work on yourself; switching it off by hand stops the automatic.

### How wide?

The headland must be a **whole number of passes** wide (pass = implement width minus overlap), or a narrow strip is left over. Take enough passes to turn comfortably: usually **2 passes** with a short mounted implement, **3** with a long or trailed one. For a sprayer, one full sprayer width.

![Example: 3 m seed drill, 3 passes = 9 m](headland-width.en.png)

*Example:* a 3 m seed drill, and the tractor needs about 10 m to turn round. 2 passes (6 m) is too tight, 3 passes (**9 m**) is comfortable. Work the main part first, then drive the 3 headland rounds, round 1 next to the edge.

### Headland per field

On the **Field** tab, **Headland...** sets the headland for the open field:

- **Width per side**: each side of the field (e.g. *North side, 210 m*) gets its own width: wide at the ends where you turn, narrow or 0 along the long sides.
- **Edit the headland line on the map**: drag its corners to where the headland should end. A corner dragged near or past the field edge sticks to the edge (no headland at that spot); it can't go outside the field.
- **Back to the same width all round** drops the field's own line and uses the width from Settings again.

Obstacles keep a headland ring of the width from Settings. A field's own line is dropped when a new boundary no longer fits round it.

### Example: headland only on the two narrow ends

![A 300 × 90 m field: 9 m headland at the west and east ends, none along the long sides](headland-ends.en.png)

A long field, 300 m east-west and 90 m north-south, worked with a 3 m drill. You drive east-west and turn at the two narrow ends.

1. Record an A-B line along the long south side, so the passes run lengthwise.
2. **Headland...** → **Width per side**. The list shows *North side, 300 m*, *East side, 90 m*, *South side, 300 m*, *West side, 90 m*.
3. Type **9** for the two short sides (east and west), **0** for the two long sides (north and south). **Save**.
4. The dashed line now crosses the field 9 m in from each end only. With *Work off in the headland*, Work switches off as you reach an end and on again after the turn.
5. At the end, drive 3 rounds at each end to work the headland.

If an end is crooked, it can show as two or three short sides: give each of them 9. Or use **Edit the headland line on the map**.

## Job log

A job starts with **Work: ON** in a field and records the date, start and end, working time, hectares worked, distance and average speed. Changing the field or disconnecting ends it. **Jobs...** (under the statistics) lists the jobs: **Export...** saves them as **CSV** (Excel), **PDF** (for printing, with a map of each job), the tracks as **KML** or **GeoJSON**, **JSON** (every detail, for other programs) or **ISOXML tasks** (each job as a finished task on its field, for farm software: times, products, and doses, area and note as comments). **End job** closes the current one.

When a job starts, the app asks **what you are doing** (sowing, spraying...): tap one, **Other...** to type your own, or **Skip**. Tap a job in **Jobs...** to change the **work type**, write a **note** (seed, rate, weather, problems) or **Delete** it. Work type and note are in every export.

While Work is on, the app also records the **track**: where you drove, with the start and end time of each stretch between pauses. **Export...** offers **PDF** with a map of each job (the field and the strip worked), **Track: KML** (opens in Google Earth) and **Track: GeoJSON** (QGIS and farm software). Deleting a job deletes its track.

## Records

**Records** (top bar) shows everything the app keeps:

- **Fields**: every field with its area, crop, lines and last job. Tap one for a small map, the **crop** and **variety** of this season and your **notes** (soil, drainage, lease). **Open** takes you to it on the driving screen; **Export** and **Delete** are there too.
- **Jobs**: all jobs, filtered by field, year and work type, with totals. Tap a job to see it on a map, edit it or export it. **Export** saves exactly the jobs shown.
- **Season**: each field against each work type done that year, with hectares, % of the field and the last date. What is *not done* shows too.
- **Spray & fertiliser**: the record of products applied, with totals per product. Add products in a job (**Edit...**): product, dose per hectare, unit and what it was against, plus the spray water. Area and total amount come from the job. **Export PDF** prints the record, **Export CSV** opens it in Excel.
- **Lines**: all A-B lines by field. Tap one to use, rename or delete it.
- **Data**: **Back up everything** and **Restore...**, and how much storage each part uses.

## Planter monitor

With a **SeedControl** planter monitor on the planter, the driving screen shows **one light per row**, at the bottom of the map. The planter connects over Bluetooth LE, next to the receiver; both work at the same time.

1. **Settings → Planter monitor**: tick *Show the planter rows*, then press **Find planter...** and tap your planter (e.g. *SeedControl-1A2B*). Android asks for the Bluetooth (nearby devices) permission the first time.
2. The planter is remembered and connected again by itself, also after it was switched off.

The lights, one per row, numbered from the left as seen from the seat, driving forward: row 1 is the left row, as on the planter monitor.

- **Green**: the row sows well.
- **Yellow**: a warning. The row still sows, but not well: check it at the next headland.
- **Red**: an alarm. The row is not sowing properly: stop and check it.
- **Grey with a number**: the planter is not working (raised or standing), nothing to check.
- **Grey with a dash** and *no connection*: no message from the planter for 3 s. This never means "all OK": check that the planter monitor is on and within Bluetooth range.

Under a yellow or red light the reason:

- *no seed*: the sensor sees no seeds although the planter moves. Usually the hopper is empty or the seed disc does not turn.
- *blocked*: the sensor is covered: a blocked seed tube, or dirt or dust on the sensor.
- *misses*: too many gaps in the row (empty places where a seed should be). Check the seed disc, the vacuum (if the planter has one) and the speed.
- *doubles*: too many double seeds (two seeds in one place). Check the seed disc and the setting that removes extra seeds.

The caption above the lights says what is connected: *Planter* or *Seed drill* (then each light is a section), *Planter: simulation* in **yellow** when the planter runs its own test (no real sowing, no alarm sound; the statistics still count it, handy for a test in the yard), or *Planter: no connection*.

When a row turns red while sowing, a short sound plays and the screen says which row. Switch it off in **Settings → Sound alerts**. A seed drill with sections shows one light per section the same way.

### Planter settings from the tablet

With newer SeedControl firmware, the planter's own settings can be changed from the **Planter** tab:

- **Micro-granules: ON/OFF** and **Spot dosing: ON/OFF**: switch with one tap.
- **Planter settings...**: seed spacing and row spacing (in cm), the no-seed alarm distance, the misses / doubles warning, the minimum speed, and the micro-granule doser (rate, spot dosing, each row's doser).
- **Save on the planter** sends only what you changed. The planter checks every value; if one is out of range it changes nothing and the pop-up says why. Saved values are used at once.
- Changes made on the planter's own web page show up within a few seconds.
- The target seeds/ha in the statistics comes from the planter's seed and row spacing (10000 ÷ (seed spacing × row spacing)), unless you typed a target in Settings.
- With older firmware the tab says so; update SeedControl to use this.

### Planter details on the map

- The strip with the lights shows the planter's averages in its top line: seeds/ha, singulation and the trip area.
- While the strip is shown, the map draws the tractor a little higher, so the strip sits behind it and never covers it.
- Under each light: seeds/ha in thousands (*20.6k*) and the spacing, or the reason in orange when the row warns or alarms.
- **The rows are painted on the map**: while Work is on, the worked strip is drawn row by row in the colour each row had. Green rows look like any worked ground; a **yellow** strip means that row warned there, a **strong red** strip that it was in alarm. Afterwards you see exactly where seed is missing. The colours are kept with the field's worked area.
- The implement width is split evenly into the rows, so choose the planter as the implement (its real working width).

### Work follows the planter

Tick **Settings → Planter monitor → Work follows the planter**: Work switches on while the planter is **lowered and moving**, and off when it is raised (headland, road) or standing. The Work button shows *AUTO · from the planter*.

- Tap Work by hand and AUTO pauses (*by hand until the planter is raised*) until the planter has been raised and lowered again.
- Without a message from the planter for 3 s, Work stays as it is (*AUTO · no planter signal*): a lost connection never switches it.

### Planting statistics

Tap the row lights (or **Statistics ▸**): the **Planter** tab opens in the side panel, next to Drive, Field and Lines, so the map and the lightbar stay free. Tap the lights again (or the **Drive** tab) to go back. The Planter tab is there only with the planter monitor on.

- **Seeds/ha**: the average of all rows, and the target if you set one.
- **Singulation**: the share of seeds placed one by one (100 % minus misses and doubles).
- **Sown (trip)**: the area sown since you last pressed **Reset trip**, and the planter's own total.
- **Work rate**: hectares per hour at the current speed.
- Below, one line per row: spacing, seeds/ha, misses and doubles.

The figures are averages over the last 100 m of each row, so they are steady. **Orange** means that row is more than 10 % off the target (or off the other rows when there is no target), or has more than 5 % misses or doubles.

Set up once in **Settings → Planter monitor**:

- **Row spacing** in cm (for a seed drill: the section width). Empty = the planter's own value, else 70 cm.
- **Target seeds per hectare**, optional.

### Planter screen (no map)

When you only want to watch the planter, for example on a tractor without the GPS receiver: **☰ Menu → Planter screen (no map)**, or **Settings → Planter monitor → Open the planter screen**.

- One big card per row with its colour, the reason, seeds/ha, spacing, misses and doubles.
- Below: average seeds/ha, singulation, speed and the trip area.
- Speed, distance and area come from the planter's own sensor, so **no receiver is needed**.
- The same alarm sound and message as on the driving screen.
- **Map** goes to the driving screen, **Reset trip** starts the trip area again from 0.
- Tick **Open the app with the planter screen** to start the app on this screen every time.

## Sound alerts

**Settings → Sound alerts**: field edge ahead, left the field, RTK Fix lost and back, corrections stopped, connection lost, off the line. Each sounds once per event, also with the tablet on silent. **Test sound** checks the volume.

### Steering by ear

**Settings → Sound alerts → Guidance beeps**: short beeps that come faster the further you are off the line, so you can watch the field instead of the screen.

- **High tone**: steer right. **Low tone**: steer left.
- Quiet within the set distance of the line (e.g. 10 cm), and when far off (changing passes, turning).
- Only with RTK Fix and when moving. Loudness is the tablet's media volume.

## Satellite map

**Settings → Map**. Map squares are downloaded once and kept on the tablet. **Download map for the open field** fetches the whole field in advance (best over Wi-Fi), so the map also works without internet.

## Backup

**Settings → Backup → Save backup** (or **Records → Data → Back up everything**) writes one file with everything: settings, fields, lines, jobs with products and notes, tracks and worked areas. **Restore** on another tablet replaces everything there with it, so jobs stay linked to their fields. Older backup files (settings and fields) still work. The file contains the NTRIP password: keep it private.

### Automatic backup

**Settings → Backup → Automatic backup**: the app saves a backup by itself every day and after each job.

1. Switch it on and choose a folder on the tablet (e.g. create *Documents/Centriranje*).
2. The first backup is made at once; below it says when the last one was.

- The folder is outside the app, so the backups stay even if the app is uninstalled.
- The newest 10 automatic backups are kept; your own files in the folder are not touched.
- To restore: **Restore** and pick the newest *Centriranje auto ...* file.

## Simulator

**Settings → Simulator → Use the simulator**, then go back: a virtual tractor with RTK fix starts in the open field. Use **− / +** for speed, **< | >** to steer, **Auto** to follow the line, **To field** to jump into the field.

## When something is wrong

- **No position / Bluetooth: connected, but no data**: the receiver is off or not wired to the ESP32/Pi, or the baud rate differs.
- **RTK FLOAT / NO RTK**: no corrections. Check the internet and the NTRIP settings; the top bar shows the NTRIP state.
- **The map stays empty**: no internet when the area was first shown. Download the field map over Wi-Fi.
- **Lines are off by a constant amount**: check the antenna offsets in **Settings → Vehicle**, or use **Snap**.
