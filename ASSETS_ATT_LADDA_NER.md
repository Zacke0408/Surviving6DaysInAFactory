# Assets att ladda ner – *Survive 6 Days in Abandoned Factory*

Spelet är fullt spelbart redan nu. Allt som syns och hörs genereras av koden: figurerna är byggda av lådor och ljuden är syntetiska. Varje sak kan bytas ut mot en riktig fil. Lägg filen i rätt mapp under `Assets/Resources/` med **exakt** det namn som står nedan (utan filändelse, så `Stalker.fbx` blir `Stalker`). Spelet använder den automatiskt nästa gång du trycker Play. Du behöver inte ändra någon kod.

Mapparna skapas automatiskt när Unity har laddat skripten:

```
Assets/Resources/Audio/      ljud och musik
Assets/Resources/Models/     3D-modeller (prefabs eller .fbx)
Assets/Resources/Textures/   texturer (+ valfri normal map: Namn_Normal)
Assets/Resources/UI/         bilder till menyer och jumpscares
```

Prioritera i den här ordningen. Ljud gör mest för skräcken, sedan monstren, sedan miljön.

---

## 1. Ljud – `Assets/Resources/Audio/` (viktigast!)

> ✅ **Klart:** Alla ljudeffekter och all musik nedan är på plats: klippta, volymjusterade och döpta. Originalfilerna ligger i `Assets/Nedladdat/Ljud_original/`. **Det enda som saknas är monsterrösterna, `laugh` och `scream_far`.**
>
> **Varianter:** Lägg `namn_0`, `namn_1`, `namn_2` … så slumpar spelet mellan dem och spelar aldrig samma två gånger i rad. Det finns till exempel 8 grusfotsteg och 3 olika åskor.
>
> **Nya namn:** `rain_indoor` är regnet som smattrar på taket när man är inne. `step_gravel_0…` är fotstegen utomhus. Inomhus hörs åskan dämpad genom väggarna.

### Monsterröster: spela in dem själva!
De syntetiska rösterna är bara robotmorrande. Spela in er själva med mobilen eller i **Audacity** (gratis). Sänk tonhöjden (Effect → Pitch, cirka −6 halvtoner) och lägg på lite Distortion och Reverb.

| Filnamn | Repliken |
|---|---|
| `voice_iseeyou` | "I see you" |
| `voice_gotyou` | "FINALLY I GOT YOU" |
| `voice_lifeover` | "FINALLY YOUR LIFE IS OVER NOW" |
| `voice_killedhim` | "I finally killed him! Now nothing can stop me from killing the others!" |
| `voice_bossintro` | "You came to me. Now nothing can stop me!" |
| `laugh` | det lilla monstrets äckliga skratt |
| `scream_far` | skrik långt borta |

### Ljudeffekter
Sökord för [freesound.org](https://freesound.org) står inom parentes. Välj CC0 om det går.

| Filnamn | Vad |
|---|---|
| `wind`, `rain` | vind och regn, loopar (*wind howling loop*, *heavy rain loop*) |
| `thunder` | åska |
| `buzz` | surrande lysrör, loop (*fluorescent light buzz*) |
| `step_concrete_0` … `_3` | Nicks fotsteg på betong, 4 varianter |
| `step_metal_0` … `_3` | fotsteg på metall (catwalk och ventiler) |
| `step_heavy_0` … `_2` | tunga monsterfotsteg (*heavy metal footstep*) |
| `step_skitter_0` … `_2` | det lilla monstrets snabba steg |
| `step_robot_0` … `_2` | robotsteg med servo-ljud |
| `door_open`, `door_slam`, `bang`, `gate` | dörr som knarrar, dörr som smäller, monster som bankar (BAM!), grinden som låses |
| `chainsaw`, `chainsaw_sputter` | motorsåg (loop) och motorsåg som hackar |
| `growl`, `roar`, `screech`, `monster_breath` | morrning, vrål, jumpscare-skrik, monsterandning |
| `breath_calm`, `breath_stress`, `heartbeat`, `gasp`, `hurt` | Nicks andning (loopar), hjärtslag, flämtning, skadeljud |
| `gun_pistol`, `gun_rifle`, `gun_ak`, `gun_empty`, `reload` | vapen |
| `punch`, `kick`, `stomp`, `swish`, `hit_metal`, `hit_flesh` | slag, spark, stamp, kniv, träff |
| `valve`, `steam`, `power_on`, `machine_rumble` | ventiler, ånga (grön rök), strömmen slås på, maskin |
| `radio`, `save`, `pickup`, `ui_click` | walkie-talkie, spara, plocka upp, menyklick |
| `keypad_beep`, `keypad_ok`, `keypad_wrong` | kodlåset |   
| `skill_tick`, `skill_good`, `skill_fail` | skill check-minigamen |
| `build`, `robot_beep`, `servo`, `zap` | Bo bygger, robotvännen, servomotor, elstöt |
| `siren`, `crow` | polissiren (loop), kråka |

### Musik
Gratis skräckmusik finns till exempel på [pixabay.com/music](https://pixabay.com/music/) (sök *horror ambient*, *horror chase*).

| Filnamn | När |
|---|---|
| `music_menu` | startmenyn |
| `music_explore` | lugn men obehaglig, när man utforskar |
| `music_creepy` | långsam och läskig, spelas ibland |
| `music_chase` | stressig, när man blir jagad |
| `music_boss` | stressig, i bossfighten |

---

## 2. Karaktärer – `Assets/Resources/Models/`

Det enklaste är **[Mixamo](https://www.mixamo.com)** (gratis, kräver ett Adobe-konto). Där finns färdiga figurer med animationer: *Idle*, *Walking*, *Running*, *Zombie Attack*, *Dying*, *Sitting*. Ladda ner som **FBX for Unity**. I Unity: markera filen, välj Rig → **Humanoid**, tryck Apply.

| Filnamn | Vem | Tips |
|---|---|---|
| `Stalker` | huvudmonstret och bossen: svart, röda ögon, cirka 2,1 m | robot eller mutant på Mixamo, gör materialet svart |
| `ChainsawRobot` | rostig metall, motorsåg som arm, taggar | sök *rusty robot* eller *chainsaw* på Sketchfab |
| `Crawler` | det lilla monstret, halvt människa | *zombie* eller *mutant*, gör den liten och grönaktig |
| `Robot` | de gamla, trasiga robotarna | *old robot* eller *sci-fi robot* |
| `Bo` | ung, blont hår, mustasch, blå hängselbyxor, verktyg | en *worker/mechanic* på Mixamo |
| `Greta`, `Omar`, `Elsa` | de tre försvunna | Greta i arbetskläder, Omar i vaktuniform, Elsa i labbrock |
| `Police`, `Paramedic` | i slutsekvensen | |
| `RobotFriend` | Bos lilla robot (cirka 0,7 m) | *cute robot* |

**Animationsfiler** (till exempel från Mixamo) läggs i `Assets/Animationer/`. Det spelar ingen roll vilken Mixamo-figur de laddades ner med, för Unity ställer automatiskt in dem som Humanoid och tar bara rörelsen, så de fungerar på alla monster. Hamnar de i `Resources/Models` flyttas de dit automatiskt.

**Animationer:** Markera monstrets animationsfiler, eller mappen de ligger i, och välj **Tools → Create Monster Animator**. Då skapas en färdig Animator Controller:
- `Speed` (Float): blend tree Idle (0), Walk (1,5), Run (5)
- `IsChasing` (Bool), `Attack` (Trigger), `Stunned` (Trigger), `Grab` (Bool), `Dead` (Bool)
- `Crawl` (Bool): kryprörelse i ventilationerna, med blend tree för kryp-idle, kryp och snabbt kryp

Klippen hittas på sina namn (*idle*, *walk*, *run*, *crawl/crouch*, *attack*, *stun/hit/hurt*, *grab*, *death/dying*). Om en prefab är markerad får den controllern direkt. För det lilla monstret: ladda ner Mixamo-animationen **Crawling** (och gärna *Crouch Idle*).

Gör en **prefab** av figuren med Animator Controllern på och lägg prefaben i `Models/` med rätt namn. Figuren ska titta längs blå pil (+Z). Storleken skalas automatiskt.

---

## 3. Rekvisita och fordon – `Assets/Resources/Models/`

Bra källor:
- **Unity Asset Store**, gratis paket. Sök *abandoned factory*, *industrial props*, *hospital*, *police car*.
- **[Sketchfab](https://sketchfab.com)**, filtrera på *Downloadable*.
- **[Poly Haven](https://polyhaven.com/models)**, helt gratis (CC0).

| Filnamn | Vad |
|---|---|
| `Locker`, `Barrel`, `Dumpster`, `Bed` | gömställena: rostigt skåp, tunna, soptunna, sjukhussäng |
| `Machine`, `MachineWithRobot`, `Conveyor`, `Shelf`, `Crates`, `Workbench` | fabriksmiljön |
| `Truck`, `Car`, `PoliceCar`, `Ambulance` | lastbil, Nicks bil, polisbil, ambulans |
| `SaveDesk` | sparplatsen (bord med gammal radio) |
| `Flashlight` | ficklampan i handen |
| `Weapon_Fists`, `Weapon_Knife`, `Weapon_Pistol`, `Weapon_Rifle`, `Weapon_AK47` | vapen i handen (first person) |
| `Item_Battery`, `Item_Food`, `Item_Healthkit`, `Item_PistolAmmo`, `Item_RifleAmmo`, `Item_Key`, `Item_Fuse`, `Item_RobotPart`, `Item_Pistol`, `Item_Rifle`, `Item_AK47`, `Item_Knife`, `Item_Flashlight`, `Item_Backpack` | föremål på marken |

### Klart från Asset Store (30 november)

De nedladdade paketen är uppackade i `Assets/AssetStore/`. Bara de filer som används finns med, och texturerna är högst 2K. Prefabsen i `Resources/Models` byggs av **Tools → S6D → Build Models From Asset Store**. Det verktyget:
- gör om materialen till URP
- ställer in figurerna som Humanoid
- bygger Animator Controllers (`Assets/Animations/`)
- vänder modellerna rätt

Vill du byta en modell ändrar du tabellen överst i `Assets/Scripts/Editor/S6DModelBuilder.cs` och kör menyvalet igen.

| Namn | Modell |
|---|---|
| `Stalker` | Monster Mutant 7, svartfärgad, egna animationer |
| `ChainsawRobot` | Robot 1, rostfärgad, med Petrol Chainsaw i handen |
| `Crawler` | Zombie Male AAB, grönaktig |
| `Robot` | Cyber Soldier, rostfärgad |
| `RobotFriend` | Sci-fi Drones, Scout Rockie |
| `Bo` | Bubba the Handyman (hjälm och verktygsbälte) |
| `Greta`, `Elsa` | npc casual set |
| `Omar`, `Police` | Bodyguards |
| `Paramedic` | Protective suit man |
| Rekvisita och fordon | Locker, Metal Barrels, Dumpster, horror-paketets säng och bord med Radio, Metal Rack, Wooden Crates, Truck Levo, Police Interceptor, Ambulance |
| Föremål | Survival Tools, Key and Lock, Ammo, AKM, Rusty Knife, ryggsäck från Bags, ficklampa |

**Saknas fortfarande:**
- `Car` (Nicks bil)
- `Machine`, `MachineWithRobot`, `Conveyor`, `Workbench`
- alla `Weapon_*` (vapen i handen)
- `Item_Pistol`, `Item_Rifle`, `Item_Fuse`, `Item_RobotPart`
- **animationer:** Dying/Death och Sitting från Mixamo. Utan dem ligger döda figurer i första bildrutan av *Getting Up*, och sittande figurer hukar.

---

## 4. Texturer – `Assets/Resources/Textures/` (gör det "så realistiskt som möjligt")

Ladda ner från **[Poly Haven](https://polyhaven.com/textures)** eller **[ambientCG](https://ambientcg.com)** (CC0, gratis). Ta 1K eller 2K och använd filen som heter *diffuse*, *albedo* eller *color*. Normal map är valfri: lägg den bredvid med `_Normal` på slutet och sätt Texture Type till **Normal map** i Unity.

| Filnamn | Sökord |
|---|---|
| `Concrete` (+ `Concrete_Normal`) | *concrete wall* |
| `ConcreteFloor` | *concrete floor dirty* |
| `Rust` | *rusty metal* |
| `Metal` | *metal plate* |
| `Asphalt` | *asphalt wet* |
| `Wood` | *wood planks old* |
| `Tile` | *tiles dirty* (sjukhuset) |
| `Cloth`, `Skin` | tyg och hud (används på figurerna av lådor) |
| `ChainLink` | stängsel. **Måste ha genomskinlighet (alpha)**, sök *chain link fence* (PNG) |

---

## 5. Bilder – `Assets/Resources/UI/`

| Filnamn | Vad |
|---|---|
| `MainMenuBackground` | (valfri) bild bakom menyn. Annars visas den riktiga 3D-fabriken i regnet. |
| `LoadingScreen` | laddningsbilden: Nick som springer, monster som tittar, kråkor. Rita den själva eller generera den! |
| `Jumpscare_Stalker`, `Jumpscare_Chainsaw`, `Jumpscare_Crawler` | ansiktena som fladdrar upp vid jumpscare |

---

## Licenser
Assets med **CC0** får man använda fritt. **CC-BY** betyder att man måste skriva vem som gjorde dem, till exempel i en credits-lista. Om ni någon gång vill sälja eller publicera spelet ska ni kontrollera licensen för varje sak.
