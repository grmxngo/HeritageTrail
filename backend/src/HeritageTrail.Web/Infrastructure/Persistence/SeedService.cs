using HeritageTrail.Web.Application.Common;
using HeritageTrail.Web.Configuration;
using HeritageTrail.Web.Models;
using Microsoft.AspNetCore.Identity;
using MongoDB.Bson;
using MongoDB.Driver;

namespace HeritageTrail.Web.Infrastructure.Persistence;

/// <summary>
/// Seeds initial categories, heritage sites, programmes, gallery items, About pages, contact info, and accounts when the database is empty.
/// </summary>
public static class SeedService
{
    /// <summary>Media-library path of one site photograph: /images/sites/{slug}/img{number}.jpg.</summary>
    private static string Img(string slug, int i, string ext = ".jpg") => $"/images/sites/{slug}/img{i}{ext}";

    /// <summary>Runs the seed for the configured mode. See the class remarks for the rules.</summary>
    public static async Task RunAsync(MongoContext db, EnvironmentConfig config, ILogger logger, IWebHostEnvironment env)
    {
        // 0. Whatever happens next, the indexes exist after this line (also on a database that is never seeded).
        await db.EnsureIndexesAsync();

        // 1. Decide whether to seed at all.
        if (config.SeedMode == "None") return;
        if (env.IsProduction() && config.SeedMode == "Reset")
            throw new InvalidOperationException("Reset seeding is disabled in Production.");

        // A standalone MongoDB has no multi-document transactions. Save the small seed batch
        // before any writes so retries keep the same IDs, links, dates and account hashes.
        var pending = db.Database.GetCollection<BsonDocument>("pendingSeed");
        var key = new BsonDocument("_id", "initial");
        if (config.SeedMode != "Reset")
        {
            var interrupted = await pending.Find(key).FirstOrDefaultAsync();
            if (interrupted != null)
            {
                logger.LogWarning("Resuming interrupted initial load of {Database}", db.DatabaseName);
                await ApplyAsync(db, interrupted);
                return;
            }
            // Includes existing installations created before the journal was introduced.
            if (await db.Users.Find(FilterDefinition<User>.Empty).AnyAsync()) return;
        }

        // 2. Work out the admin account. In demo mode a well-known account is created; otherwise the
        //    credentials must come from the environment and the password must be long.
        var demoSeed = Environment.GetEnvironmentVariable("HT_DEMO_SEED") == "true";
        var adminEmail = Environment.GetEnvironmentVariable("HT_ADMIN_EMAIL") is { Length: > 0 } email ? email : demoSeed ? "admin@heritagetrail.local" : "";
        var adminPassword = Environment.GetEnvironmentVariable("HT_ADMIN_PASSWORD") is { Length: > 0 } password ? password : demoSeed ? "Admin123!" : "";
        if (!InputRules.IsEmail(adminEmail) || (!demoSeed && adminPassword.Length < 12) || adminPassword.Length < 8)
            throw new InvalidOperationException("First launch requires HT_ADMIN_EMAIL and HT_ADMIN_PASSWORD (at least 12 characters), or explicit HT_DEMO_SEED=true for local assessment.");

        // 3. In Reset mode, drop the content collections first (members' accounts go too).
        if (config.SeedMode == "Reset")
        {
            await pending.DeleteOneAsync(key);
            foreach (var name in new[]
            {
                "users", "categories", "sites", "events", "interests", "gallery",
                "aboutPages", "queries", "invitations", "contactMessages", "contactInfos"
            })
            {
                try { await db.Database.DropCollectionAsync(name); }
                catch (MongoCommandException) { /* the collection did not exist yet — nothing to drop */ }
            }

            // Reset drops indexes with the collections. Recreate constraints before inserting any data.
            await db.EnsureIndexesAsync();
        }
        logger.LogInformation("Seeding {Database} ({Mode})", db.DatabaseName, config.SeedMode);

        // 4. Accounts: the admin, plus one demo member in demo mode (the test suite signs in with it).
        //    Passwords are hashed with the same PasswordHasher the registration API uses.
        var hasher = new PasswordHasher<User>();
        var admin = new User { Name = "HeritageTrail Admin", Email = adminEmail.Trim().ToLowerInvariant(), Role = DomainContracts.AdminRole };
        admin.PasswordHash = hasher.HashPassword(admin, adminPassword);
        var users = new List<User> { admin };
        if (demoSeed)
        {
            var demo = new User { Name = "Demo Visitor", Email = "demo@heritagetrail.local", Role = DomainContracts.MemberRole };
            demo.PasswordHash = hasher.HashPassword(demo, "Demo123!");
            users.Add(demo);
        }

        // 5. The five categories named by the brief.
        var categories = new[]
        {
            new Category { Name = "Temples" },
            new Category { Name = "Monuments" },
            new Category { Name = "Forts" },
            new Category { Name = "Palaces" },
            new Category { Name = "Museums" }
        };

        // 6. The heritage sites. Each one carries the fields of the brief's "Heritage Site Link" (name, location,
        //    historical background, architecture and significance) plus cultural background, facts, coordinates,
        //    a timeline and its photographs. Acropolis Museum and Topkapı Palace are flagged as associated locations.
        var sites = new[]
        {
            new HeritageSite
            {
                Name = "Angkor Wat", Slug = "angkor-wat", Category = "Temples", Location = "Siem Reap, Cambodia",
                HistoricalBackground = "Suryavarman II, king of the Khmer Empire, commissions Angkor Wat in the early 12th century as a state temple for Vishnu — its original name, Vrah Vishnuloka, honours the god and perhaps the deified king himself. Work runs from about 1122 until his death around 1150, leaving some bas-reliefs unfinished. After the Chams sack Angkor and Jayavarman VII shifts the capital to Angkor Thom, the temple turns gradually Buddhist from the late 13th century onward. It is never fully abandoned: 17th-century inscriptions record Japanese Buddhist pilgrims living beside Khmer locals, one celebrating the Khmer New Year here in 1632. Portuguese friar António da Madalena reaches it in 1586, but it is Henri Mouhot's 1860 travels that carry Angkor Wat to Western readers.",
                ArchitectureSignificance = "The complex covers 162.6 hectares inside a moat 190 m wide and over 5 km around — the largest religious monument in the world, raised on roughly 3 million cubic metres of fill. Three rectangular galleries climb to a quincunx of towers, the central sanctuary rising 65 m above the ground; the plan reads as Mount Meru, home of the gods, with the moat standing for the cosmic ocean. The outer gallery, 187 m by 215 m, carries nearly 1,000 square metres of bas-reliefs — what archaeologist Charles Higham calls 'the greatest known linear arrangement of stone carving' — including the Churning of the Sea of Milk with 92 asuras and 88 devas tugging the serpent Vasuki. Builders fitted five to ten million sandstone blocks, each up to 1.5 tonnes, without mortar; the stone came from quarries 40 km away at Mount Kulen, and a 2011 study identified the canal route the Khmer likely floated it down. The temple faces west — rare for a Khmer Hindu shrine — which scholars read either as a funerary intention or as a nod to Vishnu's association with the west.",
                CulturalBackground = "Angkor Wat remains a working Buddhist monastery and an active centre of worship, a continuity that largely explains why it survived while other Angkor temples did not. UNESCO inscribed it in 1992, and international conservation teams from Japan, France, Germany, India and China work on its stonework today under a UNESCO co-ordinating committee. The temple has appeared on Cambodia's national flag since 1863, and the complex now receives more than 2.5 million visitors a year.",
                Images = new() { Img("angkor-wat", 0), Img("angkor-wat", 1), Img("angkor-wat", 2), Img("angkor-wat", 3) },
                Facts = new() { "Open 05:00–17:30 daily; the 05:00 entry exists for sunrise viewing from the west causeway", "Angkor Pass: 1-day about US$37, 3-day about US$62, bought at the official ticket centre outside Siem Reap", "Best time: dawn at the west causeway — because the temple faces west, sunrise silhouettes the towers; December–January is cool and dry", "Getting there: about 20 minutes north of Siem Reap by tuk-tuk or taxi" },
                Timeline = new()
                {
                    new() { Year = "1113", Text = "Suryavarman II commissions the temple for Vishnu" },
                    new() { Year = "1177", Text = "Sacked by the Chams; the capital shifts under Jayavarman VII" },
                    new() { Year = "1860", Text = "Mouhot's account carries Angkor to the West" },
                    new() { Year = "1992", Text = "UNESCO World Heritage listing" }
                },
                Quote = new() { Text = "Grander than anything left to us by Greece or Rome.", Source = "Henri Mouhot, travel journals, 1860" },
                GuideName = "Sophal",
                Lat = 13.412521, Lon = 103.8665921,
            },
            new HeritageSite
            {
                Name = "Petra", Slug = "petra", Category = "Monuments", Location = "Ma’an, Jordan",
                HistoricalBackground = "The Nabataeans, a nomadic Arab people, settle the watered gorge of Raqmu by the 4th century BCE and grow rich taxing the incense and spice caravans between Arabia and the Mediterranean, with branch routes running to Gaza, Damascus and the Red Sea. Their real genius is hydrology: dams, cisterns and rock-cut conduits tame flash floods and store water through droughts, an artificial oasis that supports an estimated 20,000 inhabitants at the city's 1st-century CE peak. Rome annexes the kingdom in 106 CE and Hadrian grants it the name Hadriana Petra Metropolis on his visit in 130, but sea routes and the rise of Palmyra drain its trade, and the earthquake of 363 cripples the water system. Byzantine churches and 140 papyri of 6th-century contracts prove the city still lives on, yet by the early Islamic era it fades to a handful of nomads — and the West loses its location until Swiss traveller Johann Burckhardt, disguised in Arabic dress, walks the Siq in 1812.",
                ArchitectureSignificance = "Petra's monuments are carved rather than built: the Treasury (Al-Khazneh) facade, 24 m wide and 37 m tall and possibly the mausoleum of King Aretas IV, is cut straight into the cliff where the 1.2 km Siq — pinching to 3–4 m wide — suddenly opens. The facades fold Greek vocabulary into Nabataean craft: broken pediments, a central tholos, Castor and Pollux guarding the Treasury's base, evidence of the Hellenistic world arriving along the caravan routes. The Monastery (Ad Deir), 50 m wide and 45 m tall and the largest monument in the city, takes all its light through a single 8 m entrance. A theatre for about 8,500 spectators is cut so deep into the hillside that it slices through earlier tombs, and the rectangular gaps still show in the seating. The Romans later narrowed the colonnaded street and lined it with 72 columns a side.",
                CulturalBackground = "Petra still anchors the identity of the Bdoul Bedouin, who lived in its caves for generations until the government resettled them at Umm Sayhoun in the 1980s; many now work as guides and craftspeople around the park, and UNESCO inscribed their heritage on its Intangible Cultural Heritage list. The site draws close to a million visitors a year, and conservation teams battle erosion, salt weathering and flood damage through a running series of international projects. UNESCO listed Petra in 1985, and a 2007 popular poll named it one of the New 7 Wonders of the World.",
                Images = new() { Img("petra", 0), Img("petra", 1), Img("petra", 2), Img("petra", 3) },
                Facts = new() { "Open about 06:00–18:00 in summer, closing earlier in winter; entry is on foot or by horse-cart through the Siq", "1-day ticket about 50 JD with a night's stay in Jordan (90 JD without); the candlelit 'Petra by Night' walk, usually Monday, Wednesday and Thursday evenings, is a separate ticket", "Best time: early morning inside the Siq, when the sun angles onto the rock and the crowds are thinnest; March–May and September–November are the kindest months", "Getting there: about 3 hours south of Amman by car or bus; the park entrance is at the town of Wadi Musa" },
                Timeline = new()
                {
                    new() { Year = "4th c. BCE", Text = "Nabataeans control the incense routes from the Shara mountains" },
                    new() { Year = "106", Text = "Rome annexes the kingdom under Trajan" },
                    new() { Year = "363", Text = "Earthquake breaks the water system; the city fades" },
                    new() { Year = "1812", Text = "Burckhardt reaches the valley and names ancient Petra" }
                },
                Quote = new() { Text = "It seems very probable that the ruins in Wadi Mousa are those of the ancient Petra.", Source = "Johann Burckhardt, journal, 1812" },
                GuideName = "Nawaf",
                Lat = 30.3258363, Lon = 35.4745669,
            },
            new HeritageSite
            {
                Name = "Machu Picchu", Slug = "machu-picchu", Category = "Monuments", Location = "Cusco Region, Peru",
                HistoricalBackground = "The Inca emperor Pachacuti orders this royal estate built around 1450 — radiocarbon dating now places its occupation between about 1420 and 1530 — on a ridge 2,430 m up in cloud forest, 80 km from Cusco and over 1,000 m below it. Roughly 750 people live here, mostly yanacona retainers drawn from across the empire; skeletal studies show Andean, coastal and Amazonian ancestries living, working and being buried together. The estate serves about 80 years — smallpox may have reached its people before the conquistadors did — and it empties during the collapse of Inca rule, leaving the jungle to cover the walls. Local farmers know it throughout: Agustín Lizárraga signs his name on the Temple of the Three Windows in 1902, and on 24 July 1911 innkeeper Melchor Arteaga leads Hiram Bingham up the ridge, where an 11-year-old boy walks him to the main ruins.",
                ArchitectureSignificance = "Around 200 structures stand on the ridge in classic Inca dry-stone masonry: granite blocks shaped and fitted without mortar, trapezoidal doorways, rounded corners and offset courses that let the walls ride out five centuries of earthquakes. The builders site the city directly on fault lines — the fractured rock was a ready quarry, and the fractures help drain the 1,800+ mm of rain that falls each year. The roughly 4.9 ha of agricultural terraces are layered from stones up through gravel to rich topsoil probably carried from the valley floor, so water filters down instead of sliding the mountain away. The Intihuatana stone — Quechua for 'where the sun is tied' — casts no shadow at midday on 11 November and 30 January, and the cave of Inti Mach'ay admits sunlight only around the December solstice, when noble boys underwent their ear-piercing initiation. Excavations record about 174 burials in the caves around the site, mostly retainers rather than royalty.",
                CulturalBackground = "Peru protects the ruins and their cloud forest as a 325 km² National Historic Sanctuary (1981), home to spectacled bears and more than 420 bird species; UNESCO inscribed the site in 1983 as both cultural and natural heritage. Access is capped at 4,500 visitors a day routed through timed one-way circuits, and the Inca Trail requires a licensed guide and permits that sell out months ahead. The artifacts Bingham shipped to Yale came home for good in 2012 and are displayed at the Casa Concha museum in Cusco; the site now receives over 1.5 million visitors a year.",
                Images = new() { Img("machu-picchu", 0), Img("machu-picchu", 1), Img("machu-picchu", 2), Img("machu-picchu", 3) },
                Facts = new() { "Timed circuit tickets (foreign adults about 150 soles) sell out in high season; Huayna Picchu and the big mountain climbs cost extra and need advance permits", "Circuits run about 06:00–17:30; buses from Aguas Calientes start around 05:30 for sunrise viewers", "Best time: May–October dry season, first circuit of the morning — the cloud-forest mist usually burns off by mid-morning", "Getting there: train from Cusco or Ollantaytambo to Aguas Calientes, then the 8.6 km bus road up — or the 4-day Inca Trail (guide required, permits months ahead)" },
                Timeline = new()
                {
                    new() { Year = "~1450", Text = "Royal estate built for the emperor Pachacuti" },
                    new() { Year = "1572", Text = "Abandoned during the wars of the Spanish conquest" },
                    new() { Year = "1911", Text = "Bingham's expedition reaches the ridge with local farmers as guides" },
                    new() { Year = "1983", Text = "UNESCO World Heritage listing" }
                },
                Quote = new() { Text = "The sight held me spellbound.", Source = "Hiram Bingham, field notes, 1911" },
                GuideName = "Rosa",
                Lat = -13.164341, Lon = -72.5450094,
            },
            new HeritageSite
            {
                Name = "Taj Mahal", Slug = "taj-mahal", Category = "Monuments", Location = "Agra, India",
                HistoricalBackground = "Mumtaz Mahal dies on 17 June 1631, giving birth to her fourteenth child, and her husband — the Mughal emperor Shah Jahan — commissions a tomb on the Yamuna that occupies more than 20,000 artisans for over two decades. Court historians record the grief as real: the emperor withdraws from state affairs for a week and gives up music and fine dress for two years. The mausoleum itself is finished in 1648 and the full 17-hectare complex by 1653, at a recorded cost of about ₹32 million — roughly US$827 million in today's money. In 1658 his son Aurangzeb deposes him and confines him to Agra Fort, where the emperor spends eight years looking at the tomb across the river until his burial beside Mumtaz in 1666.",
                ArchitectureSignificance = "The tomb stands on a 95.5 m square plinth, its marble onion dome rising 23 m on a drum of 18.4 m inner diameter to a gilded finial, flanked by four minarets over 40 m tall deliberately pitched outward so a collapsing tower falls away from the tomb. The white marble comes from Makrana in Rajasthan, and 28 varieties of stone — jade and crystal from China, turquoise from Tibet, lapis lazuli from Afghanistan, sapphire from Sri Lanka, carnelian from Arabia — are cut and fitted into it as parchin kari (pietra dura) inlay. A board of architects under Ustad Ahmad Lahori directs the work alongside an Ottoman dome specialist and the calligrapher Amanat Khan, who sizes his Qur'anic thuluth script larger on the high panels so it reads true from below. The charbagh garden breaks Mughal convention by placing the tomb at the far end rather than the centre, and the Archaeological Survey argues the Yamuna itself was designed in as one of the rivers of Paradise.",
                CulturalBackground = "The Taj Mahal still functions as a mausoleum — the cenotaphs in the main chamber are false, and the real graves of Mumtaz Mahal and Shah Jahan lie in the crypt below, aligned toward Mecca. The Archaeological Survey of India administers it as a Monument of National Importance inside a 10,400 km² 'Taj Trapezium Zone' of emissions controls, imposed because air and river pollution were yellowing the marble. About five million people visit a year under a three-hour timed limit, and the marble shifts tone with the light — pinkish at dawn, white at midday, gold under the moon.",
                Images = new() { Img("taj-mahal", 0), Img("taj-mahal", 1), Img("taj-mahal", 2), Img("taj-mahal", 3) },
                Lat = 27.1750075, Lon = 78.0421013,
                Facts = new() { "Open from one hour before sunrise to 45 minutes before sunset, closed Fridays; full-moon night viewing runs except in Ramadan", "Tickets (2024): about ₹1,100 for foreign visitors, ₹540 for SAARC/BIMSTEC citizens, ₹50 for Indians; visits are limited to three hours", "Best time: dawn, when the marble reads pink and the crowds are thinnest — December and January mornings can bring fog", "Getting there: 10 minutes from Agra Cantonment station by auto-rickshaw; polluting vehicles stop short of the complex, so expect a walk or electric-bus shuttle from parking" },
                Timeline = new()
                {
                    new() { Year = "1631", Text = "Mumtaz Mahal dies in childbirth; Shah Jahan vows a tomb" },
                    new() { Year = "1632", Text = "Work begins on the Yamuna bank" },
                    new() { Year = "1643", Text = "The mausoleum is effectively complete" },
                    new() { Year = "1653", Text = "Gardens, gatehouse and mosque finish the ensemble" }
                },
                Quote = new() { Text = "A teardrop on the cheek of time.", Source = "Rabindranath Tagore, on the Taj Mahal" },
            },
            new HeritageSite
            {
                Name = "The Great Wall", Slug = "great-wall", Category = "Forts", Location = "Northern China",
                HistoricalBackground = "The warring states of China raise the first northern walls in the 7th century BCE — rammed earth and stone against steppe raiders — and in 221 BCE the First Emperor joins the surviving stretches into a single frontier while demolishing the walls that divided his new empire internally. Later dynasties, Han and non-Han alike, repair and extend the system at enormous cost, working to the principle of 'build and move on' — a shifting border, never a fixed line. The wall travellers recognise today is overwhelmingly Ming: after the catastrophe of the 1449 Tumu defeat, the dynasty rebuilds in brick and stone and raises perhaps as many as 25,000 watchtowers, with general Qi Jiguang adding 1,200 in the capital's approaches alone. Even this barrier ends by invitation — in 1644 the Ming general Wu Sangui opens the gates at Shanhai Pass to the Manchus, who take Beijing and found the Qing.",
                ArchitectureSignificance = "A 2012 state survey counts 21,196 km of walls, trenches and natural barriers across all dynasties, of which the Ming system measures 8,850 km. The Ming sections differ from their earthen predecessors: brick and cut stone faced over rammed earth, bonded with sticky-rice mortar — rice soup mixed with slaked lime — and crowned with crenellations whose gaps run about 30 cm tall and 23 cm wide. Signal towers on the high points relayed smoke and fire along the line, and barracks, stables and armouries lined the wall's inner face. At Jinshanling the wall traces 11 km over ridge crests between 5 and 8 m high and 6 m wide at the base, threading 67 watchtowers; at Mutianyu a 2.25 km restored stretch links the Juyongguan and Gubeikou approaches to the capital.",
                CulturalBackground = "UNESCO inscribed the wall in 1987, but 'the Great Wall' is really hundreds of walls: about half the recorded sites lie in Inner Mongolia and Hebei, and 22% of the Ming line has already vanished through erosion, quarrying and the theft of inscribed bricks. Badaling, the first section opened to the public in modern China, absorbs nearly ten million visitors a year under a 65,000-per-day cap, while Mutianyu and Jinshanling spread the numbers over quieter ridges. The Chinese name itself, wanli changcheng or 'ten-thousand-li wall', uses ten thousand in its classical sense of countless — the number was always poetic, not measured.",
                Images = new() { Img("great-wall", 0), Img("great-wall", 1), Img("great-wall", 2), Img("great-wall", 3) },
                Lat = 39.0953442, Lon = 112.3541328,
                Facts = new() { "Mutianyu is open about 07:00–18:00 with longer summer hours; a shuttle runs from the ticket gate to the wall itself", "Tickets: Mutianyu entry about 40 CNY plus the shuttle, with cable car and toboggan charged separately; Badaling costs similar but caps at 65,000 visitors a day", "Best time: weekday morning once the first tour buses clear — Mutianyu or Jinshanling for the half-wild skyline away from the crowds", "Getting there: about 1.5 hours from Beijing by road or tourist bus to Mutianyu; Jinshanling runs 2–2.5 hours, usually with a transfer at Miyun" },
                Timeline = new()
                {
                    new() { Year = "7th c. BCE", Text = "First walls raised against steppe raids" },
                    new() { Year = "221 BCE", Text = "Qin unifies the northern lines after conquering the states" },
                    new() { Year = "1368-1644", Text = "The Ming rebuilds the brick-and-stone wall that survives" },
                    new() { Year = "2012", Text = "State survey measures 21,196 km of the Ming system" }
                },
                Quote = new() { Text = "Until you reach the Great Wall, you are no hero.", Source = "Mao Zedong, poem 'The Long March', 1935" },
            },
            new HeritageSite
            {
                Name = "Forbidden City", Slug = "forbidden-city", Category = "Palaces", Location = "Beijing, China",
                HistoricalBackground = "The Yongle emperor moves his capital from Nanjing to Beijing and builds the Forbidden City between 1406 and 1420, with more than a million workers labouring fourteen years. Precious nanmu logs travel from the jungles of the southwest and 'golden bricks' are baked in Suzhou for the floors of its great halls. Twenty-four emperors — fourteen Ming and ten Qing — occupy its courts between 1420 and 1924, the year republican troops expel the last emperor, Puyi, from the Inner Court. The Palace Museum opens in 1925 and has administered the complex ever since.",
                ArchitectureSignificance = "The complex holds 980 surviving buildings with 8,886 bays of rooms on a 961-by-753-metre rectangle — the largest collection of preserved ancient wooden structures in the world. A 7.9-metre wall and a 52-metre-wide moat enclose its 72 hectares; the wall tapers from 8.62 metres at the base to 6.66 at the top around a rammed-earth core. The Hall of Supreme Harmony rises about 30 metres on three tiers of white marble, nine bays wide and five deep in the emperor's symbolic numbers. Behind the Hall of Preserving Harmony, a ceremonial ramp carved from a single 16.57-metre stone of roughly 200 tonnes reaches the palace by ice-sledge road. Yellow glazed tiles mark the imperial monopoly everywhere but the library (black, against fire) and the crown prince's residences (green, for growth).",
                CulturalBackground = "UNESCO inscribes the palace as World Heritage in 1987 for its place in the development of Chinese architecture. The Palace Museum now cares for over 1.86 million artefacts — among them 340,000 ceramics and one of the world's largest collections of 18th- and 19th-century timepieces — and receives around 14 million visitors a year. The palace's central axis still organises Beijing itself, running south through Tiananmen Square and north over Jingshan's artificial hill.",
                Images = new() { Img("forbidden-city", 0), Img("forbidden-city", 1), Img("forbidden-city", 2), Img("forbidden-city", 3) },
                Lat = 39.9172757, Lon = 116.3907694,
                Facts = new() { "Closed Mondays; open about 08:30–17:00, entering through the Meridian Gate", "Book the first slot of the day — the great courts are emptiest and the light is low", "The clock gallery displays over a thousand imperial timepieces, largely British- and Chinese-made", "Metro lines 1/2 to Tiananmen East, then a 5-minute walk north" },
                Timeline = new()
                {
                    new() { Year = "1406-1420", Text = "Built under the Yongle emperor" },
                    new() { Year = "1644", Text = "The Qing enters Beijing; the palace serves both courts" },
                    new() { Year = "1912", Text = "The last emperor abdicates; the inner court stays until 1924" },
                    new() { Year = "1925", Text = "The Palace Museum opens to the public" }
                },
            },
            new HeritageSite
            {
                Name = "Topkapı Palace", Slug = "topkapi-palace", Category = "Palaces", Location = "Istanbul, Türkiye",
                HistoricalBackground = "Mehmed the Conqueror begins the palace in 1459, six years after taking Constantinople, on the promontory where the acropolis of ancient Byzantion stood. Süleyman the Magnificent expands it between 1520 and 1560, and after fire destroys the Old Palace in 1541 the imperial harem moves in — breaking Mehmed's own decree that no women reside where government is conducted. Mimar Sinan rebuilds the kitchens and enlarges the harem, baths and shoreline pavilions after the fire of 1574. In 1856 Abdülmecid I moves the court to the new Dolmabahçe Palace, and a decree of 3 April 1924 opens Topkapı as a museum of the young republic.",
                ArchitectureSignificance = "The palace defies European expectations — travellers call it 'irregular, asymmetric, non-axial and un-monumental', while the Ottomans name it the Palace of Felicity. Four courtyards deepen behind the Imperial Gate, each more restricted than the last; only the sultan rides through the Gate of Salutation, a privilege inherited from Byzantine ceremony. Sinan's kitchens run ten domed buildings under twenty wide chimneys, cooking daily for about 4,000 people, and the Tower of Justice — the palace's tallest structure — carries a golden-grilled window through which the sultan watches council deliberations unseen. The harem spreads through more than 400 rooms along the Golden Path, its courtyards housing everyone from the queen mother to the eunuch guard. Walls up to three metres thick carry the complex through earthquakes, most recently that of 1999.",
                CulturalBackground = "The palace anchors the Historic Areas of Istanbul, UNESCO-listed in 1985. Its kitchens hold 10,700 pieces of Chinese porcelain, among the finest collections in the world, and the treasury displays the emerald-hilted Topkapı Dagger, made in 1747 for a shah of Persia assassinated before it could be delivered. The Chamber of Sacred Relics, which preserves the mantle of Muhammad, still draws Muslim pilgrims.",
                Images = new() { Img("topkapi-palace", 0), Img("topkapi-palace", 1), Img("topkapi-palace", 2), Img("topkapi-palace", 3) },
                Facts = new() { "Closed Tuesdays; open about 09:00–18:00 in summer", "The Harem requires a separate ticket inside the palace — allow an extra hour for it", "Morning light falls across the terraces above the Bosphorus", "Tram T1 to Gülhane, then 5 minutes uphill to the Imperial Gate" },
                Timeline = new()
                {
                    new() { Year = "1460s", Text = "Mehmed the Conqueror begins the palace" },
                    new() { Year = "16th c.", Text = "Suleiman's court expands the Harem quarters" },
                    new() { Year = "1856", Text = "The court moves to Dolmabahce on the Bosphorus" },
                    new() { Year = "1924", Text = "Opens as a museum of the young republic" }
                },
                GuideName = "Elif",
                Lat = 41.011344, Lon = 28.9832034,
                IsAssociated = true
            },
            new HeritageSite
            {
                Name = "Acropolis Museum", Slug = "acropolis-museum", Category = "Museums", Location = "Athens, Greece",
                HistoricalBackground = "The first Acropolis museum, finished on the rock itself in 1874, overflows as excavations multiply — and when Greece asks for the Parthenon marbles back, officials in London answer that the country has nowhere worthy to display them. Four design competitions follow between 1976 and 1999, the third annulled when sensitive ruins surface beneath the foundations. Bernard Tschumi, with Greek architect Michael Photiadis, wins the final invited competition by lifting the building on pillars above the archaeology. The museum opens on 20 June 2009, after three tower cranes move the sculptures the 280 metres from the rock over four months without mishap.",
                ArchitectureSignificance = "The building floats above the Makrygianni excavation on pillars seated in bedrock, riding roller bearings rated for a magnitude-10 earthquake; glass floors leave the classical-to-Byzantine neighbourhood visible — and, since 2019, walkable — below. The ground floor ramps upward like the ascent to the sacred rock itself. In the Parthenon Gallery the whole top storey rotates to match the temple's cardinal orientation, and 48 columns stand at the ancient spacing so that pediments, metopes and frieze face outward as they did on the building, lit through glass walls. More than 4,250 objects fill 14,000 square metres of display.",
                CulturalBackground = "The museum's central argument is the gap: plaster casts hang where the originals sit in London and elsewhere, waiting for return. It anchors Athens' pedestrian archaeology spine from the Acropolis metro station to the slopes of the rock, and on August full-moon nights it stays open until midnight, free, with concerts in the courtyard.",
                Images = new() { Img("acropolis-museum", 0), Img("acropolis-museum", 1), Img("acropolis-museum", 2), Img("acropolis-museum", 3) },
                Lat = 37.9685331, Lon = 23.7284706,
                Facts = new() { "Open about 09:00–20:00 in summer; Mondays run shorter", "Tickets €15 in summer, €10 in winter (2024 rates)", "Metro Akropoli exits directly at the museum entrance", "Go in the first hour — the glass floor over the excavation glows in morning light" },
                Timeline = new()
                {
                    new() { Year = "1836", Text = "A small museum rises on the Acropolis itself" },
                    new() { Year = "1976", Text = "First architectural competition for a new building" },
                    new() { Year = "2009", Text = "Tschumi's museum opens at the foot of the rock" },
                    new() { Year = "2009-", Text = "The excavated neighbourhood shows below the glass floor" }
                },
                IsAssociated = true
            },
            new HeritageSite
            {
                Name = "Colosseum", Slug = "colosseum", Category = "Monuments", Location = "Rome, Italy",
                HistoricalBackground = "Vespasian begins the amphitheatre around 72 CE on the drained lake of Nero's Golden House, returning to the public an area the emperor had seized for himself. A reconstructed inscription records that he pays for it 'from his general's share of the booty' taken from the Jewish Temple in Jerusalem after 70. Titus opens it in 80 with inaugural games during which, Dio Cassius reports, 9,000 wild animals die. Gladiatorial fights are last mentioned around 435 and animal hunts continue until at least 523; the great earthquake of 1349 then collapses the south outer ring, its fallen stone feeding Rome's palaces and churches.",
                ArchitectureSignificance = "The ellipse spans 189 by 156 metres under a 48-metre outer wall on a 24,000-square-metre footprint — the largest amphitheatre the Romans ever build. More than 100,000 cubic metres of travertine go up without mortar, locked by some 300 tonnes of iron clamps that later stone-robbers hack out, leaving the pockmarks visible today. Eighty numbered entrances, pottery-shard tickets and the vomitoria behind the seats let a crowd modern estimates put near 50,000 disperse within minutes. Beneath the sand-covered wooden floor, Domitian's two-level hypogeum runs lifts, cages and eighty vertical shafts that raise animals and scenery to the surface. Around the attic, 240 mast corbels once carried the velarium, an awning rigged by sailors drafted from the fleet at Misenum.",
                CulturalBackground = "The Colosseum stands within the UNESCO-listed Historic Centre of Rome (1980), at the heart of an archaeological park that includes the Forum and the Palatine. Each Good Friday the pope leads the Way of the Cross here, and the arcades light gold at night whenever a death sentence is commuted anywhere in the world.",
                Images = new() { Img("colosseum", 0), Img("colosseum", 1), Img("colosseum", 2), Img("colosseum", 3) },
                Lat = 41.8909421, Lon = 12.491903,
                Facts = new() { "Timed entry; the arena floor and hypogeum require separate tickets", "Doors open about 08:30 — book the first slot for low sun through the arches", "The upper two levels are open on guided visits only", "Metro line B stops at Colosseo, at the monument's door" },
                Timeline = new()
                {
                    new() { Year = "72-80", Text = "The Flavian amphitheatre rises on Nero's lake" },
                    new() { Year = "80", Text = "Inaugural games run for a hundred days" },
                    new() { Year = "1349", Text = "The great earthquake collapses the south outer ring" },
                    new() { Year = "1749", Text = "Papal decree ends quarrying; the arena is consecrated" }
                },
                Quote = new() { Text = "While the Colosseum stands, Rome shall stand.", Source = "The Venerable Bede, 8th century" },
            },
            new HeritageSite
            {
                Name = "Chichen Itza", Slug = "chichen-itza", Category = "Monuments", Location = "Yucatán, Mexico",
                HistoricalBackground = "Maya of the northern Yucatán found the city, and around 800 CE a group called the Itzá — 'those who speak our language brokenly', as locals name them — move in and give the place its name: 'at the mouth of the well of the Itzá'. Between 900 and 1050 Chichen Itza rules as regional capital, trading through its port of Isla Cerritos for obsidian from central Mexico and gold from the south. Its earliest inscribed date reads 832 and its last 998; power fades by about 1100, yet the Sacred Cenote keeps its pilgrimage role into the colonial era. Excavation by the Carnegie Institution from 1923 restores the Temple of Warriors and the Caracol, opening a century of research.",
                ArchitectureSignificance = "The ceremonial core packs about 5 square kilometres laced by more than 80 paved causeways (sacbeob), and its buildings once carried paint in red, green, blue and purple. El Castillo rises about 30 metres — nine terraces of 2.57 metres each crowned by a 6-metre temple on a 55.3-metre base — and wholly encases an earlier pyramid whose jade-inlaid jaguar throne archaeologists uncovered in the 1930s. The Great Ball Court, 168 by 70 metres with 8-metre walls, is the largest and best preserved in Mesoamerica; its panels show a ballplayer decapitated, the wound bleeding serpents. The Sacred Cenote yawns 60 metres across, its water 27 metres below the cliff rim. Round El Caracol, with openings cut to the path of Venus, serves as a proto-observatory.",
                CulturalBackground = "UNESCO lists the site in 1988, and in 2007 El Castillo joins the New Seven Wonders by worldwide vote. Climbing the monuments is prohibited — access to El Castillo closed after a fatal fall in 2006 — and the state of Yucatán bought the land under the monuments in 2010. The Great Museum of Chichen Itza opened beside the Maya Train station in 2024 with over a thousand pieces.",
                Images = new() { Img("chichen-itza", 0), Img("chichen-itza", 1), Img("chichen-itza", 2), Img("chichen-itza", 3) },
                Facts = new() { "Open about 08:00–17:00 daily", "Arrive at opening for cool air and thin crowds — or 20–21 March for the serpent shadow", "A sound-and-light show runs most evenings", "About 1.5 hours by bus from Mérida or Valladolid" },
                Timeline = new()
                {
                    new() { Year = "~600", Text = "The city rises as a regional power in the northern lowlands" },
                    new() { Year = "~1000", Text = "Toltec influence reshapes the Great Ball Court" },
                    new() { Year = "1531", Text = "Montejo claims the site for Spain" },
                    new() { Year = "1988", Text = "UNESCO World Heritage listing" }
                },
                Quote = new() { Text = "Here were the remains of a cultivated, polished, and peculiar people.", Source = "John Lloyd Stephens, Incidents of Travel, 1843" },
                GuideName = "Diego",
                Lat = 20.6828763, Lon = -88.5687184,
            },
            new HeritageSite
            {
                Name = "Pyramids of Giza", Slug = "giza", Category = "Monuments", Location = "Giza, Egypt",
                HistoricalBackground = "Three kings of the Fourth Dynasty raise the necropolis within a single century, about 2600–2500 BCE: Khufu's Great Pyramid (completed around 2560 BCE), then Khafre's pyramid with the Great Sphinx, then Menkaure's, finished around 2510 BCE. A workers' town excavated beside the pyramids reveals bakeries, breweries, a copper workshop, a hospital and cemeteries of paid labourers buried with bread and beer — evidence that dismantles the old slave-labour story. The diary of the inspector Merer, found at Wadi el-Jarf in 2013, records his crew hauling Tura limestone to the Great Pyramid by boat. Hellenistic writers list the Great Pyramid among the Seven Wonders of the World; it is the only one still standing.",
                ArchitectureSignificance = "The Great Pyramid consumes 5.5 million tonnes of limestone and 8,000 tonnes of granite, most of it quarried on the plateau, with fine white casing brought by barge from Tura across the Nile — a few casing blocks survive at its base, and Khafre's pyramid keeps its casing at the apex. Its sides align with the cardinal points to within a fifteenth of a degree. At 146.6 metres it remains the tallest structure on earth for nearly 3,800 years, until a cathedral spire in England surpasses it. Khafre's pyramid, on higher ground and at a steeper angle, only looks the larger of the two. Workers shift the blocks on wooden sledges over ground wetted with water to cut friction.",
                CulturalBackground = "UNESCO inscribes Giza in 1979 within 'Memphis and its Necropolis — the Pyramid Fields from Giza to Dahshur'. The Sphinx keeps the Dream Stele between its paws, where Thutmose IV records the god who promised him kingship for clearing away the sand. Cairo's streets now run to the ticket gate, and the nearby Grand Egyptian Museum displays the restored Khufu ship found sealed in its pit beside the pyramid in 1954.",
                Images = new() { Img("giza", 0), Img("giza", 1), Img("giza", 2), Img("giza", 3) },
                Lat = 29.9707813, Lon = 31.1242335,
                Facts = new() { "Open about 07:00–17:00, with a sound-and-light show after dark", "Interior tickets are limited and sold separately — take the first entry", "Late afternoon light flatters the Sphinx view from the east side", "30–60 minutes from central Cairo by taxi, or metro to Giza then taxi" },
                Timeline = new()
                {
                    new() { Year = "~2560 BCE", Text = "The Great Pyramid is completed for Khufu" },
                    new() { Year = "~2532 BCE", Text = "Khafre's pyramid and the Sphinx follow" },
                    new() { Year = "1954", Text = "The sealed solar-boat pit is found intact at the south face" },
                    new() { Year = "1979", Text = "UNESCO lists the Memphis necropolis with Giza" }
                },
                Quote = new() { Text = "This pyramid was built in twenty years.", Source = "Herodotus, Histories, Book II" },
            },
            new HeritageSite
            {
                Name = "Stonehenge", Slug = "stonehenge", Category = "Monuments", Location = "Wiltshire, England",
                HistoricalBackground = "Stonehenge evolves across at least 1,500 years of building, from the first circular bank and ditch around 3100 BCE to the last known works around 1600 BCE. The earliest enclosure, with its 56 Aubrey holes, serves as a cremation cemetery — the earliest known in the British Isles — and strontium analysis shows some of the dead grew up in Wales, near the bluestone quarries. Around 2600–2400 BCE the builders raise the great sarsen circle and five trilithons, fixing the midsummer sunrise and midwinter sunset into the axis of the whole monument. Work at Waun Mawn in Wales suggests some bluestones first stood in an earlier circle there, later dismantled and carried east — Stonehenge may preserve a migration's memory.",
                ArchitectureSignificance = "The sarsen circle, about 30 metres across, uses roughly 30 uprights each around 4 metres high and weighing about 25 tonnes, topped by lintels locked with mortise-and-tenon joints and linked to one another by tongue-and-groove — woodworking techniques translated into stone, unique among contemporary monuments. The masons dress each stone so the uprights widen slightly toward the top, holding the perspective true from the ground. In 2020 geochemistry matched the sarsens to West Woods, 26 kilometres north; the smaller bluestones come from the Preseli Hills of Wales roughly 240 kilometres away, where quarry faces identified in 2019 confirm they were dug out by hand. How such loads moved stays open — experiments with log tracks and greased sledges show Neolithic technology was equal to it.",
                CulturalBackground = "UNESCO listed Stonehenge with Avebury in 1986 at the heart of the densest concentration of Neolithic and Bronze Age monuments in England. English Heritage manages the stones and the National Trust holds much of the surrounding downland; visits normally follow a roped path, but the circle opens for free access at the solstices and equinoxes, when Neo-Druids and other pagans hold ceremonies through the night. A visitor centre 2.4 kilometres away interprets the wider ritual landscape.",
                Images = new() { Img("stonehenge", 0), Img("stonehenge", 1), Img("stonehenge", 2), Img("stonehenge", 3) },
                Lat = 51.1788293, Lon = -1.826183,
                Facts = new() { "Timed tickets; hours shift with the seasons (roughly 09:30–17:00, later in summer)", "Normal visits keep you on a path back from the stones; book an early-morning or evening Stone Circle Access slot to walk among them", "Park at the visitor centre off the A303 and take the shuttle, or walk the 2.4 km across the downland", "About 2 h from London: train to Salisbury, then the Stonehenge Tour bus" },
                Timeline = new()
                {
                    new() { Year = "~3000 BCE", Text = "The first henge: a bank, a ditch and timber settings" },
                    new() { Year = "~2500 BCE", Text = "The sarsen circle and trilithons are raised" },
                    new() { Year = "1880s", Text = "Pitt Rivers' survey brings modern archaeology to the plain" },
                    new() { Year = "1986", Text = "UNESCO World Heritage listing with Avebury" }
                },
            },
            new HeritageSite
            {
                Name = "Borobudur", Slug = "borobudur", Category = "Temples", Location = "Java, Indonesia",
                HistoricalBackground = "Borobudur rises from the Kedu Plain between twin volcanoes as the largest Buddhist temple in the world, built in stages from about 780 to 833 CE under the Sailendra and Sanjaya dynasties. No written record of its construction or purpose survives; scholars date it by inscriptions, relief styles and royal successions. When the court moved east and Java turned to Islam, the monument fell silent, and volcanic ash and jungle buried it for centuries — Javanese chronicles came to regard it as a place of misfortune. Stamford Raffles sent the engineer Hermann Cornelius and 200 men to clear it in 1814, and between 1975 and 1983 Indonesia and UNESCO dismantled more than a million stones and reassembled them by anastylosis.",
                ArchitectureSignificance = "The monument stacks nine platforms — six square, three circular — on a foundation roughly 118 metres square, rising 35 metres to the central stupa: read from above, a giant mandala. Some 55,000 cubic metres of andesite went into it, cut and laid without mortar, joined by knobs, indentations and dovetails, with corbelled archways and 100 carved makara gargoyles to shed monsoon water. Its galleries carry 2,672 relief panels and originally 504 Buddha statues; the upper terraces hold 72 perforated stupas, each sheltering a seated Buddha. Pilgrims traditionally climb clockwise through galleries read as the three realms of Buddhist cosmology — desire, form, formlessness — a scheme recent scholarship questions but guides still tell. The layout follows a 4:6:9 ratio measured in talas (a hand-span or face-length), a geometry with probable calendrical meaning.",
                CulturalBackground = "UNESCO listed Borobudur in 1991, and it anchors Buddhist life in Indonesia: each Waisak full moon in May or June, monks and pilgrims walk from Mendut via Pawon to Borobudur in a national-holiday procession. In a Muslim-majority country the temple is held up as proof of religious coexistence and draws more visitors than any other Indonesian monument. To protect its worn stair surfaces, access is now capped and visitors climb in bamboo slippers, ascending by the east stairs and descending by the north.",
                Images = new() { Img("borobudur", 0), Img("borobudur", 1), Img("borobudur", 2), Img("borobudur", 3) },
                Lat = -7.6079583, Lon = 110.2038245,
                Facts = new() { "Open roughly 06:30–17:00; a pre-dawn sunrise ticket (sold via the adjacent Manohara resort) opens the terraces before the public", "Ascent is one-way — up the eastern stairs, down the northern — and sarongs are handed out at the gate", "About 1 h from Yogyakarta by car or bus; most itineraries pair it with the Hindu temples of Prambanan", "Borobudur is the western point of three temples — Mendut, Pawon, Borobudur — aligned east–west, possibly an ancient pilgrimage route" },
                Timeline = new()
                {
                    new() { Year = "~800", Text = "Built as a mandala in stone under the Sailendras" },
                    new() { Year = "11th c.", Text = "Decline; volcanic ash and jungle take the hill" },
                    new() { Year = "1814", Text = "Raffles orders the site cleared and recorded" },
                    new() { Year = "1973-1983", Text = "The UNESCO anastylosis reassembles the monument" }
                },
            },
            new HeritageSite
            {
                Name = "Kinkaku-ji", Slug = "kinkaku-ji", Category = "Temples", Location = "Kyoto, Japan",
                HistoricalBackground = "The site began as the Kitayama-dai villa of the statesman Saionji Kintsune; the shogun Ashikaga Yoshimitsu bought it in 1397 and made it his retirement complex, with the Golden Pavilion believed finished by 1399. On his death his son converted the villa into a Zen temple, Rokuon-ji, according to Yoshimitsu's will. The Onin War (1467–77) burned every building on the grounds except the pavilion; fire finished the job on 2 July 1950, when a 22-year-old novice monk burned it down at half past two in the morning. The pavilion standing today dates from 1955, and the arson lives on in Yukio Mishima's novel The Temple of the Golden Pavilion (1956).",
                ArchitectureSignificance = "The three-storey pavilion stands 12.5 metres high, its top two floors sheathed in gold leaf 0.5 micrometres thick — regilded in 1986–87 with some 20 kilograms of gold, five times the thickness of the 1955 rebuilding. Each floor quotes a different world: the open, unpainted Chamber of Dharma Waters in shinden palace style; the samurai-style Tower of Sound Waves with its shrine to Kannon; and the Zen-style Cupola of the Ultimate, capped by a bronze phoenix. The pavilion works as a shariden, a reliquary for relics of the Buddha, so the gold exterior announces what it holds. It sits over Kyoko-chi, the Mirror Pond, whose ten islands are arranged so the garden path frames a new reflection at every turn — Muromachi strolling-garden design that borrows the mountains beyond as scenery.",
                CulturalBackground = "Rokuon-ji remains a working temple of the Rinzai sect attached to Shokoku-ji; 'Kinkaku-ji', Temple of the Golden Pavilion, is its popular nickname rather than its formal name. UNESCO listed it in 1994 among the 17 Historic Monuments of Ancient Kyoto. Yoshimitsu's grandson Yoshimasa echoed its design at the Silver Pavilion (Ginkaku-ji), even borrowing its upper-floor room names.",
                Images = new() { Img("kinkaku-ji", 0), Img("kinkaku-ji", 1), Img("kinkaku-ji", 2), Img("kinkaku-ji", 3) },
                Facts = new() { "Open daily about 09:00–17:00; go at opening, before the coaches arrive mid-morning", "The garden circuit is one-way and takes 30–45 minutes; you view the pavilion from the pond and hillside paths and cannot enter it", "City bus 101 or 205 from Kyoto Station, about 40 minutes; Ryoan-ji and Ninna-ji pair well on the same route", "Snow days give the classic view — gold against white — and January delivers them most reliably" },
                Timeline = new()
                {
                    new() { Year = "1397", Text = "Yoshimitsu retires into the Kitayama villa" },
                    new() { Year = "1408", Text = "The villa becomes a Zen temple of Shokoku-ji" },
                    new() { Year = "1950", Text = "A young monk burns the pavilion to ash" },
                    new() { Year = "1955", Text = "Rebuilt in gold leaf, five times thicker than before" }
                },
                Quote = new() { Text = "The Golden Temple was the most beautiful thing in the world.", Source = "Yukio Mishima, The Temple of the Golden Pavilion, 1956" },
                GuideName = "Kenji",
                Lat = 35.0395293, Lon = 135.7295373,
            },
            new HeritageSite
            {
                Name = "Alhambra", Slug = "alhambra", Category = "Palaces", Location = "Granada, Spain",
                HistoricalBackground = "Muhammad I Ibn al-Ahmar, founder of the Nasrid emirate — the last Muslim state in Iberia — began the Alhambra in 1238 on the red earth of Sabika hill, where fortifications had stood since at least the 9th century. Successive sultans rebuilt and redecorated for 250 years; the palaces' defining character dates to the 14th century under Yusuf I and Muhammad V. In January 1492 the last sultan, Muhammad XI (Boabdil), surrendered Granada without assault, and the Catholic Monarchs moved in: in the Hall of Ambassadors they signed the Alhambra Decree expelling Spain's Jews and the contract for Columbus's first voyage. Charles V set an unfinished Renaissance palace inside the walls from 1527, and Napoleon's retreating troops dynamited eight towers in 1812 — a Spanish soldier, Jose Garcia, cut the remaining fuses. Washington Irving's Tales of the Alhambra (1832), written while lodging in the empty halls, turned the ruin into a Romantic icon and drew the first restorers.",
                ArchitectureSignificance = "The Alhambra is the only medieval Islamic palace complex to survive so completely, and its unit of design is the courtyard: the Court of the Myrtles centres on a 34-by-7-metre reflecting pool, the Court of the Lions (28.7 by 15.6 metres) on twelve marble lions that once spouted water, their basin rim carrying a poem by Ibn Zamrak that describes the hydraulics. The walls are humble — rammed earth, brick, timber — dressed inside with tile mosaic (zellij), carved stucco and muqarnas vaults, all originally painted in red, blue and gold. The Hall of Ambassadors, 11.3 metres square and 18.2 metres high, holds a ceiling of 8,017 interlocking wooden pieces representing the seven heavens; the Hall of Two Sisters unfolds a muqarnas dome of more than 5,000 prismatic cells. Water reaches everything by gravity along the Sultan's Canal, drawn from the Darro above the city and feeding fountains, baths and gardens without a pump. The repeated inscription is the Nasrid motto: 'There is no victor but God.'",
                CulturalBackground = "UNESCO listed the Alhambra and the Generalife in 1984, and the complex is now among Spain's most visited monuments, its Nasrid palaces capped by timed entries booked well ahead. For Granada it remains the emblem of al-Andalus — its walls carry the poetry of Ibn al-Khatib and Ibn Zamrak, courtiers who also ran the chancery that shaped the buildings. Evening sessions light the palaces after dark.",
                Images = new() { Img("alhambra", 0), Img("alhambra", 1), Img("alhambra", 2), Img("alhambra", 3) },
                Lat = 37.1760548, Lon = -3.5881101,
                Facts = new() { "Entry is strictly timed; the half-hour Nasrid Palaces slot printed on your ticket governs the whole visit — miss it and you miss the palaces", "Open roughly 08:30–20:00 in summer with an earlier winter close, plus evening visits; buy online weeks ahead", "Buses 30 and 32 run up from central Granada, or walk the Cuesta de Gomerez in 15–20 minutes", "Allow 3–4 hours for Alcazaba, Nasrid palaces, Partal and the Generalife; wear shoes for cobbles and hills" },
                Timeline = new()
                {
                    new() { Year = "1238", Text = "Ibn al-Ahmar founds the Nasrid citadel on the Sabika hill" },
                    new() { Year = "1333-1354", Text = "The Comares and Lions palaces take their present form" },
                    new() { Year = "1492", Text = "Boabdil surrenders Granada to the Catholic monarchs" },
                    new() { Year = "1829", Text = "Irving lodges in the halls and writes the Tales" }
                },
                Quote = new() { Text = "To the traveller imbued with a feeling for the historical and poetical, the Alhambra is as much an object of devotion as is the Caaba to all true Moslems.", Source = "Washington Irving, Tales of the Alhambra, 1832" },
            },
            new HeritageSite
            {
                Name = "Rapa Nui (Easter Island)", Slug = "rapa-nui", Category = "Monuments", Location = "Easter Island, Chile",
                HistoricalBackground = "Polynesian voyagers settled Rapa Nui — called Te Pito o Te Henua, 'the navel of the world', by its first people — sometime between 300 and 1200 CE, at the most remote inhabited corner of the Pacific: 3,700 kilometres from Chile, 2,200 from Pitcairn. Over centuries the islanders carved 887 moai, monolithic ancestor figures, and raised them on stone ahu platforms near the coast. Between 1837 and 1864, for reasons still debated, islanders toppled every standing statue, probably in internal strife. Jacob Roggeveen's Dutch squadron arrived on Easter Day 1722 and gave the island its European name; the 19th century then brought disease and slave raids that cut the population to a reported 111 by 1877, and Chile took the island in 1888.",
                ArchitectureSignificance = "The 887 recorded moai range from 2 to 20 metres; most stand about 4 metres and weigh around 13 tonnes, and nearly half never left Rano Raraku, the crater whose yellow-brown volcanic tuff was the island's only source — some stand buried to the shoulder, frozen mid-carving. Finished statues received separate red scoria topknots (pukao) lowered onto their heads. The figures embody a clan's most revered forebears, believed to channel mana, spiritual power, to living leaders — which is why they stand with their backs to the sea, facing the villages. How multi-tonne statues crossed the island remains contested: islanders say they walked, and experiments have rocked five-tonne replicas upright with ropes.",
                CulturalBackground = "UNESCO inscribed Rapa Nui National Park in 1995. Since 2017 the park has been run by Ma'u Henua, an indigenous Rapa Nui body — the first autonomous institute on the island — so ticket revenue now stays local and funds conservation. The undeciphered rongorongo script, the birdman cult's stone village at Orongo, and the annual Tapati festival in early February keep the open questions and the living culture in the same frame.",
                Images = new() { Img("rapa-nui", 0), Img("rapa-nui", 1), Img("rapa-nui", 2), Img("rapa-nui", 3) },
                Lat = -27.1259317, Lon = -109.3495887,
                Facts = new() { "One national park pass covers the main sites; Rano Raraku, the quarry, allows only a single entry per ticket", "The only practical access is by air — flights connect solely with Santiago (about 5.5 h) and Tahiti", "Main sites open roughly 09:00–18:00 in high season; Orongo's clifftop village and the museum at Hanga Roa complete a 3–4 day stay", "Hire a car, bike or guide in Hanga Roa — there is no public transport — and keep to marked paths: an October 2022 wildfire irreparably damaged moai" },
                Timeline = new()
                {
                    new() { Year = "~1200", Text = "Polynesian voyagers settle the most remote inhabited island" },
                    new() { Year = "1722", Text = "Roggeveen's squadron sights the island on Easter day" },
                    new() { Year = "1877", Text = "After slave raids and epidemics, 111 islanders remain" },
                    new() { Year = "1995", Text = "Rapa Nui National Park enters UNESCO" }
                },
            },
            new HeritageSite
            {
                Name = "Sigiriya", Slug = "sigiriya", Category = "Forts", Location = "Matale, Sri Lanka",
                HistoricalBackground = "According to the Sri Lankan chronicle the Culavamsa, Kashyapa I seized the throne in 477 CE by coup, walling his father, King Dhatusena, alive; the rightful heir, Moggallana, fled to South India and vowed revenge. Expecting his return, Kashyapa moved the capital from Anuradhapura to a 180-metre granite rock rising sheer from the central plains and built palace, gardens and fortifications on and around it between 477 and 495. When Moggallana finally came, Kashyapa's army misread a battlefield manoeuvre as flight and deserted him; too proud to surrender, the king cut his own throat. The site then served as a Buddhist monastery until the 13th or 14th century, after which it slipped from record until the British surveyor Major Jonathan Forbes came on the brush-covered summit in 1831.",
                ArchitectureSignificance = "Sigiriya preserves one of the most elaborate urban plans of the first millennium: a 1.6-hectare summit palace with cisterns cut into the rock, below it water, boulder and terraced gardens that interlock geometric design with natural form. The western water gardens run on an underground conduit network fed by a reservoir to the south — gravity-driven, and their limestone-plate fountains still play in heavy rain. A sheltered pocket halfway up the rock holds the frescoes, cloud-borne women painted in sweeping strokes across what was once a decorated face 140 metres long and 40 metres high; the graffiti refer to 500 ladies, and about 22 survive. The polished 'mirror wall' beside them carries more than 1,500 poems scratched by visitors between the 8th and 10th centuries — 685 deciphered by the scholar Senarath Paranavithana — some of the earliest vernacular poetry in Sri Lanka. The final ascent passes between the carved paws of a colossal brick lion whose head collapsed long ago, the beast that gave the rock its name, Sihagiri, Lion Rock.",
                CulturalBackground = "UNESCO listed Sigiriya in 1982, and the climb of roughly 1,200 steps is a working pilgrimage through Sri Lanka's oldest documented landscape design. Buddhist monks sheltered in caves on these slopes from as early as the 3rd century BCE, so modest dress and covered shoulders matter. The mirror-wall verses anchor the rock in Sinhalese literary memory, and local guides still recite them on the way up.",
                Images = new() { Img("sigiriya", 0), Img("sigiriya", 1), Img("sigiriya", 2), Img("sigiriya", 3) },
                Lat = 7.9566634, Lon = 80.7599301,
                Facts = new() { "Open about 07:00–17:30 (or later); start at 07:00 for cool air and thin crowds", "The climb is roughly 1,200 steps, including open metal stairways bolted to the rock face — not for the acrophobic", "The site is 30 minutes from Dambulla and about 3.5 hours from Colombo by car or bus", "Pidurangala Rock, 1 km north, gives the classic dawn view across to Sigiriya for a fraction of the crowd" },
                Timeline = new()
                {
                    new() { Year = "477", Text = "Kassapa seizes the throne and builds his fortress-palace" },
                    new() { Year = "495", Text = "Moggallana defeats Kassapa; the palace passes to monks" },
                    new() { Year = "1831", Text = "Major Forbes publishes the first European account" },
                    new() { Year = "1982", Text = "UNESCO World Heritage listing" }
                },
            },
            new HeritageSite
            {
                Name = "Ephesus", Slug = "ephesus", Category = "Monuments", Location = "Selçuk, Türkiye",
                HistoricalBackground = "Attic and Ionian Greek colonists founded Ephesus in the 10th century BCE near the earlier Hittite-era settlement of Apasa, and the city became one of the twelve members of the Ionian League. Around 290 BCE Alexander's successor Lysimachus forced the population two kilometres to the present site — legend says by flooding the old town — as the River Cayster silted the ancient harbour. From 27 BCE, under Augustus, Ephesus served as capital of Roman Asia; Strabo ranked it second only to Rome, though modern estimates put its population nearer 34,000–70,000 than the 200,000 once claimed. St Paul lived here from 52 to 54 CE until the silversmiths' riot filled the Great Theatre, and the Council of 431 met in the Church of Mary. The harbour kept moving inland until trade died, and by the 15th century the city was abandoned to the marsh.",
                ArchitectureSignificance = "Curetes Street runs downhill past the Temple of Hadrian to the Library of Celsus, completed around 125 CE by a son honouring his father, a governor of Asia, whose sarcophagus lies beneath the reading hall. The library held some 12,000 scrolls in a roughly 180-square-metre interior, its facade deliberately exaggerated and turned east so the rooms caught the morning light; that facade, re-erected from original fragments between 1970 and 1978, is Ephesus' emblem. The Great Theatre seats an estimated 25,000 — believed the largest in the ancient world — and gladiatorial combats were staged here in the later Roman era. The Temple of Artemis, completed around 550 BCE with more than 100 columns some 17 metres high, ranked among the Seven Wonders; a single reconstructed column marks it today, located by John Turtle Wood under the marsh in 1869. On the slope opposite stand the Terrace Houses, six luxury Roman residences preserved under glass roofing, mosaics and frescoes still in place.",
                CulturalBackground = "UNESCO listed Ephesus in 2015, and the Austrian Archaeological Institute has excavated here continuously since 1898. Christian tradition runs deep: Ephesus is one of the seven churches addressed in Revelation, the Gospel of John may have been written here, and Justinian's Basilica of St. John stands over the traditional apostle's tomb at Selcuk, with the House of the Virgin Mary nearby drawing Catholic pilgrims. The ruins remain one of the largest and most-visited Roman sites in the eastern Mediterranean, walkable end to end in half a day.",
                Images = new() { Img("ephesus", 0), Img("ephesus", 1), Img("ephesus", 2), Img("ephesus", 3) },
                Facts = new() { "Open roughly 08:00–19:00 in summer, 08:00–17:00 in winter; enter at the Upper Gate and walk downhill, ending at the Great Theatre", "The Terrace Houses carry a separate ticket inside the site — take it; the mosaics under glass are the highlight", "The site lies 3 km from Selcuk, about 1 h from Izmir by train or bus; cruise excursions from Kusadasi crowd the marble streets after mid-morning", "There is little shade on the polished paving — carry water, a hat and grippy shoes" },
                Timeline = new()
                {
                    new() { Year = "10th c. BCE", Text = "Ionian Greeks settle the coast by the Cayster" },
                    new() { Year = "550 BCE", Text = "The Temple of Artemis, soon a wonder of the world" },
                    new() { Year = "262", Text = "The Goths burn the great temple; it is never rebuilt" },
                    new() { Year = "1869", Text = "Wood relocates the temple foundations under the marsh" }
                },
                Quote = new() { Text = "No man ever steps in the same river twice.", Source = "Heraclitus of Ephesus, 6th-5th c. BCE" },
                GuideName = "Elif",
                Lat = 37.9404456, Lon = 27.3393194,
            }
        };

        var storiesBySlug = new Dictionary<string, string>
        {
            ["angkor-wat"] = "Khmer legend says the temple was raised in one night by a divine architect; the bas-reliefs of the Churning of the Sea of Milk show gods and demons sharing the world’s first ocean.",
            ["petra"] = "Bedouin tradition says Al-Khazneh held the pharaoh’s treasure — visitors once fired bullets at the great urn, hoping to make gold fall.",
            ["machu-picchu"] = "The Incas knew the site as Pachacuti’s royal estate; Hiram Bingham’s 1911 expedition introduced the ‘lost city’ to the world.",
            ["taj-mahal"] = "Stories say Shah Jahan planned a mirror tomb in black marble across the river — cut short when his son imprisoned him at Agra Fort.",
            ["great-wall"] = "In the Meng Jiangnü legend, a woman’s tears brought the wall down when she learned her husband had died building it.",
            ["forbidden-city"] = "Popular belief counts 9,999 and a half rooms — half a room short of heaven, so only the Jade Emperor could hold ten thousand.",
            ["topkapi-palace"] = "For four centuries sultans ruled from Topkapi; the Harem’s intrigue fuelled Ottoman histories and European novels alike.",
            ["acropolis-museum"] = "The missing Parthenon sculptures remain the museum’s open story — casts wait beside empty spaces for the originals’ return from London.",
            ["colosseum"] = "Medieval pilgrims said 'as long as the Colosseum stands, Rome stands' — the amphitheatre survived as fortress, quarry and shrine.",
            ["chichen-itza"] = "At each equinox a serpent shadow crawls down El Castillo’s stair — the Maya’s Kukulkan descending to earth.",
            ["giza"] = "Herodotus wrote that a hundred thousand men built Khufu’s pyramid in twenty years; later estimates put the workforce in the tens of thousands.",
            ["stonehenge"] = "Geoffrey of Monmouth had Merlin carry the stones from Ireland by magic; how the 25-tonne sarsens were moved is still debated.",
            ["borobudur"] = "Pilgrims walk ten galleries that tell the life of Buddha — the journey from the base of desire to the summit of enlightenment.",
            ["kinkaku-ji"] = "Yoshimitsu gilded his retirement villa until it glowed above the pond; his son converted it into a Zen temple in his memory.",
            ["alhambra"] = "The last Nasrid king, Boabdil, is said to have sighed at the pass where he last saw Granada — the 'Moor’s sigh'.",
            ["rapa-nui"] = "Islanders say the moai walked from the quarry to their platforms; in 2012 researchers moved a replica standing to test the legend.",
            ["sigiriya"] = "Kashyapa built his palace on the lion rock after seizing the throne; the great paws of a carved lion still guard the staircase.",
            ["ephesus"] = "Ephesus held one of the Seven Wonders — the Temple of Artemis — and, by tradition, the tomb of John the Evangelist."
        };
        // 7. Attach each site's legend (shown in the collapsible "The story" block of the public page).
        foreach (var site in sites)
        {
            if (storiesBySlug.TryGetValue(site.Slug, out var story))
            {
                site.Story = story;
            }
        }

        // 8. Films: a site gets a film only when the file really exists in the media library (wwwroot/videos).
        var webRoot = env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");
        foreach (var site in sites)
        {
            if (File.Exists(Path.Combine(webRoot, "videos", site.Slug + ".webm")))
            {
                site.Video = $"/videos/{site.Slug}.webm";
            }
        }

        //    The same rule holds for the illustrated explainer films.
        foreach (var site in sites)
        {
            // Only sites that have an illustrated explainer film in the media library get one; the check on disk
            // makes sure the page never points at a film that is missing.
            if (File.Exists(Path.Combine(webRoot, "videos", "explainers", site.Slug + ".webm")))
            {
                site.ExplainerVideo = $"/videos/explainers/{site.Slug}.webm";
            }
        }

        // 9. Programmes. Their dates are written relative to today so the database always has a past to show
        //    ("conducted") and a future to announce ("going to happen"), whatever day it is seeded.
        var now = DateTime.UtcNow.Date;
        HeritageSite Site(string slug) => sites.First(s => s.Slug == slug);

        // "At(+7, 7, 0, zone)" means 07:00 venue time, seven days from today. The clock time is converted to the
        // UTC instant it stands for, exactly as the admin form does when it saves a programme.
        DateTime At(int daysFromToday, int hour, int minute, string zone)
        {
            var local = DateTime.SpecifyKind(now.AddDays(daysFromToday).AddHours(hour).AddMinutes(minute), DateTimeKind.Unspecified);
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var tz)) throw new InvalidOperationException($"Unknown time zone '{zone}' in the seed.");
            return TimeZoneInfo.ConvertTimeToUtc(local, tz);
        }

        // The four kinds of the brief are all present: heritage walks, cultural activities, an exhibition and
        // an awareness talk. Negative day numbers are the programmes that have already taken place.
        var events = new[]
        {
            new Event
            {
                Title = "Temple Walk — Angkor", Slug = "temple-walk-angkor", Type = "walk", PosterUrl = "/images/events/temple-walk-angkor.jpg",
                Description = "Meet on the west causeway as the first light hits the towers, then read the outer-gallery bas-reliefs panel by panel with a site guide — the Churning of the Sea of Milk, Suryavarman II's battles, and the apsaras carved between them. Two hours at dawn pace, ending with the second gallery's thousand Buddhas. Bring water and shoulder cover; the galleries are a living place of worship.",
                SiteId = Site("angkor-wat").Id, TimeZone = "Asia/Phnom_Penh", StartDate = At(7, 7, 0, "Asia/Phnom_Penh"), EndDate = At(7, 9, 0, "Asia/Phnom_Penh"),
                Venue = "Angkor Wat west causeway",
                Itinerary = new() { "06:45 — Meet Sophal at the west causeway; torches off as the sky lightens behind the towers.", "07:15 — Start at the south end of the outer gallery and read the Churning of the Sea of Milk panel by panel.", "08:00 — Move through the second gallery and the thousand Buddhas as the light turns gold.", "08:45 — Coffee and questions on the causeway steps; wrap by 09:00." },
                GuideName = "Sophal",
            },
            new Event
            {
                Title = "Petra by Night", Slug = "petra-by-night", Type = "cultural", PosterUrl = "/images/events/petra-by-night.jpg",
                Description = "Walk the 1.2 km Siq by candlelight and step out on the Treasury lit by some 1,500 paper lamps, with live rababa music and caravan stories at the facade. Ninety minutes, on a path that is flat but uneven underfoot — wear closed shoes. Runs about twice weekly and fills up; reserve ahead.",
                SiteId = Site("petra").Id, TimeZone = "Asia/Amman", StartDate = At(11, 20, 30, "Asia/Amman"), EndDate = At(11, 22, 0, "Asia/Amman"),
                Venue = "The Siq, Petra",
                Itinerary = new() { "20:15 — Collect a candle at the visitor centre and enter the Siq as the day gates close.", "20:50 — Emerge at the Treasury: the facade by lamplight, then sit for the Bdoul rababa set.", "21:20 — Nawaf tells the story of the incense caravans on the colonnaded street.", "21:45 — Walk back under the stars as the candles are doused behind the group; out by 22:00." },
                GuideName = "Nawaf",
            },
            new Event
            {
                Title = "Sunrise Walk — Machu Picchu", Slug = "sunrise-walk-machu-picchu", Type = "walk", PosterUrl = "/images/events/sunrise-walk-machu-picchu.jpg",
                Description = "Take the first bus up from Aguas Calientes in the dark and watch sunrise from the watch post above the Guardhouse, then walk Circuit 2 past the Temple of the Sun, the Intihuatana stone and the farming terraces. Three hours with a guide, on timed-entry tickets you arrange in advance. Bring layers — the cloud forest starts cold and finishes bright.",
                SiteId = Site("machu-picchu").Id, TimeZone = "America/Lima", StartDate = At(15, 5, 30, "America/Lima"), EndDate = At(15, 8, 30, "America/Lima"),
                Venue = "Machu Picchu entrance",
                Itinerary = new() { "05:30 — Join the first bus queue at Aguas Calientes and ride up the switchbacks in the dark", "06:10 — Take your place at the watch post above the Guardhouse as the sun clears the ridge", "07:00 — Walk Circuit 2 with Rosa: the Temple of the Sun, the Intihuatana, the sacred rock", "08:00 — How the terraces work — drains, soil layers, earthquake resistance — before the crowds crest at 08:30" },
                GuideName = "Rosa",
            },
            new Event
            {
                Title = "Mughal Marble Talk", Slug = "mughal-marble-talk", Type = "awareness", PosterUrl = "/images/events/mughal-marble-talk.jpg",
                Description = "A seated hour in the garden forecourt: artisans from Agra's inlay families cut and set carnelian, jade and lapis exactly as the Taj's pietra dura was made, and our researchers unpack who drew what on the architects' board. No ticket needed beyond garden entry. Bring questions — the last stretch is open floor.",
                SiteId = Site("taj-mahal").Id, TimeZone = "Asia/Kolkata", StartDate = At(21, 15, 0, "Asia/Kolkata"), EndDate = At(21, 16, 0, "Asia/Kolkata"),
                Venue = "Agra heritage centre",
                Itinerary = new() { "15:00 — Watch an Agra inlay artisan cut and fit a pietra dura panel, tool by tool.", "15:15 — The architects' board: who designed what in the 1632–1653 build, as the documents record it.", "15:35 — Charbagh geometry: read the four-part garden as a measured diagram, axes on paper.", "15:50 — Open questions with the researchers; bring your own." },
            },
            new Event
            {
                Title = "Colosseum Night Walk", Slug = "colosseum-night-walk", Type = "cultural", PosterUrl = "/images/events/colosseum-night-walk.jpg",
                Description = "The amphitheatre after the day gates close: the two-level hypogeum lit from below, the lifts and cages that raised gladiators and beasts to the arena floor, and the seating map explained tier by tier. Seventy-five minutes in small groups, ending at the arena line by the 1749 consecration cross. Wear flat soles — travertine is unforgiving at night.",
                SiteId = Site("colosseum").Id, TimeZone = "Europe/Rome", StartDate = At(9, 19, 30, "Europe/Rome"), EndDate = At(9, 21, 0, "Europe/Rome"),
                Venue = "Colosseum south entrance",
                Itinerary = new() { "19:30 — Enter by the south entrance once the daytime visitors have cleared.", "19:50 — Descend into the hypogeum by lamplight: lifts, traps and the backstage of the shows.", "20:30 — Walk the seating map — senators, citizens, foreigners and the poor — who sat where, and why.", "20:50 — Stand on the arena floor line at the 1749 consecration cross; out by 21:00." },
            },
            new Event
            {
                Title = "Stonehenge Solstice Watch", Slug = "stonehenge-solstice-watch", Type = "cultural", PosterUrl = "/images/events/stonehenge-solstice-watch.jpg",
                Description = "Solstice dawn from the roped circuit: the sun clearing the heel stone and the great trilithon framed against first light, followed by an honest talk on the 20th-century restorations — which stones stand where the builders put them, and which were re-erected. Two hours, cold by design, reached by shuttle from the visitor centre. Bring flasks and warm layers.",
                SiteId = Site("stonehenge").Id, TimeZone = "Europe/London", StartDate = At(18, 5, 0, "Europe/London"), EndDate = At(18, 7, 0, "Europe/London"),
                Venue = "Stonehenge visitor centre",
                Itinerary = new() { "04:15 — Meet at the visitor centre for the shuttle, or walk the 2 km out to the bank.", "04:50 — Take your place on the roped circuit as the sun clears the heel stone.", "05:40 — Walk the circuit with the guide: the 20th-century restorations and what is original where.", "06:15 — Breakfast debrief on the Cursus and the barrows; done by 07:00." },
            },
            new Event
            {
                Title = "Giza Plateau Walk", Slug = "giza-plateau-walk", Type = "walk", PosterUrl = "/images/events/giza-plateau-walk.jpg",
                Description = "The whole plateau on foot: the Great Pyramid circuit, the queens' pyramids, the Sphinx view terrace, and the workers' cemetery tombs with their painted reliefs of the crews who built the pyramids. Three hours at walking pace. Pyramid interiors need separate tickets — buy early if you want Khufu's chamber — and bring water and a hat; shade is scarce.",
                SiteId = Site("giza").Id, TimeZone = "Africa/Cairo", StartDate = At(24, 6, 30, "Africa/Cairo"), EndDate = At(24, 9, 0, "Africa/Cairo"),
                Venue = "Giza plateau gate",
                Itinerary = new() { "06:30 — Enter at the plateau gate at opening; see the Great Pyramid from the north-west corner in low light.", "07:15 — Walk Khafre's causeway down to the Sphinx view terrace at the first angle of light.", "08:00 — Stop at the solar-boat pit found sealed in 1954 and see what it held.", "08:30 — End at the workers' town and cemetery: bakeries, barracks, and the crews' own tombs." },
            },
            new Event
            {
                Title = "Ming Wall Walk", Slug = "ming-wall-walk", Type = "walk", PosterUrl = "/images/events/ming-wall-walk.jpg",
                Description = "Mutianyu from watchtower 14 to 23: the Ming wall riding a knife-edge ridge, brick-cased on both faces, with the north-east beacon line in view the whole way. Two and a half hours with steps up and down; the toboggan descent is optional and worth it. Meet at the shuttle gate with water and grippy shoes.",
                SiteId = Site("great-wall").Id, TimeZone = "Asia/Shanghai", StartDate = At(-20, 8, 0, "Asia/Shanghai"), EndDate = At(-20, 11, 0, "Asia/Shanghai"),
                Venue = "Mutianyu, Great Wall",
                Itinerary = new() { "08:00 — Take the shuttle up from the Mutianyu gate and start at watchtower 14.", "08:45 — Climb the knife-edge stretch between towers 19 and 20, pausing for the ridge views.", "09:45 — Brick-casing and beacon mechanics explained on tower 21 — how an alarm crossed the frontier.", "10:30 — Toboggan down (or cable car) and tea at the wall-foot farmstay; back by 11:00." },
            },
            new Event
            {
                Title = "Alhambra Night Tour", Slug = "alhambra-night-tour", Type = "cultural", PosterUrl = "/images/events/alhambra-night-tour.jpg",
                Description = "The Nasrid palaces after dark: the Court of the Lions still and lit, the Hall of the Ambassadors by lamplight, and stucco shadows that shift as the lamps move. Ninety minutes in capped groups; the Generalife gardens are not on this route. Wear flat shoes for the cobbles.",
                SiteId = Site("alhambra").Id, TimeZone = "Europe/Madrid", StartDate = At(-14, 21, 0, "Europe/Madrid"), EndDate = At(-14, 22, 30, "Europe/Madrid"),
                Venue = "Alhambra, Granada",
                Itinerary = new() { "21:00 — Enter by the Justice Gate after dusk and climb the Sabika hill by lamplight.", "21:20 — Comares Palace: the Hall of the Ambassadors, its cedar ceiling picked out by lamp.", "22:00 — The Court of the Lions: the fountain still and lit, its twelve marble lions named.", "22:20 — End in the Partal gardens at Irving's window — the room where the Tales were written." },
            },
            new Event
            {
                Title = "Borobudur Sunrise Walk", Slug = "borobudur-sunrise-walk", Type = "walk", PosterUrl = "/images/events/borobudur-sunrise-walk.jpg",
                Description = "Sunrise entry from the Manohara gate: the east-face terraces first as the light comes up over the Merapi cone, then the full clockwise circuit of the relief galleries read as one story, level by level down to the hidden foot. Three hours; a sarong is provided at the gate. The pre-dawn start beats both the heat and the tour buses.",
                SiteId = Site("borobudur").Id, TimeZone = "Asia/Jakarta", StartDate = At(-30, 5, 0, "Asia/Jakarta"), EndDate = At(-30, 7, 0, "Asia/Jakarta"),
                Venue = "Borobudur temple",
                Itinerary = new() { "04:30 — Collect your sarong and torch at the Manohara gate and walk up in the dark", "05:15 — Watch sunrise from the top terrace over the Merapi cone and the mist fields below", "05:50 — Circumambulate clockwise, reading the relief galleries as one narrative on the way down", "06:40 — See the Karmawibhangga reliefs on the hidden foot — the carved base kept from view; back at the gate by 07:00" },
            },
            new Event
            {
                Title = "Parthenon Casts — Exhibition", Slug = "parthenon-casts-exhibition", Type = "exhibition",
                Description = "The Parthenon Gallery hangs plaster casts where the originals sit in London. This exhibition sets casts and surviving marbles side by side and walks the frieze panel by panel with a researcher, from the cavalcade of the north frieze to the seated gods of the east. Drop in any time between 10:00 and 16:00; two guided viewings a day. A museum entry ticket is required.",
                SiteId = Site("acropolis-museum").Id, TimeZone = "Europe/Athens", StartDate = At(13, 10, 0, "Europe/Athens"), EndDate = At(13, 16, 0, "Europe/Athens"),
                Venue = "Acropolis Museum, Parthenon Gallery",
                Itinerary = new() { "10:00 — Doors open: the casts in the gallery, lit by the glass walls as the temple's own stones were.", "11:00 — Guided viewing: the west frieze and the horsemen, read panel by panel.", "14:00 — Researcher's talk: how a cast is made, and why the gaps are left empty.", "15:00 — Open viewing; questions answered in the gallery until 16:00." },
            }
        };

        // 10. The gallery: 12 archival site plates (distinct from directory cover frames) and 6 field plates from
        //     programmes already conducted, each explicitly linked to its site or conducted programme.
        var gallery = new[]
        {
            new GalleryItem { Caption = "Sandstone reflection across the western moat at first light — Angkor Wat, Cambodia", ImageUrl = Img("angkor-wat", 3), RefType = "site", RefId = Site("angkor-wat").Id },
            new GalleryItem { Caption = "Rose-red sandstone colonnades above the theatre ridge — Petra, Jordan", ImageUrl = Img("petra", 3), RefType = "site", RefId = Site("petra").Id },
            new GalleryItem { Caption = "Granite agricultural terraces stepping toward the Urubamba gorge — Machu Picchu, Peru", ImageUrl = Img("machu-picchu", 3), RefType = "site", RefId = Site("machu-picchu").Id },
            new GalleryItem { Caption = "Symmetrical charbagh water axis framed by red sandstone pavilions — Taj Mahal, India", ImageUrl = Img("taj-mahal", 1), RefType = "site", RefId = Site("taj-mahal").Id },
            new GalleryItem { Caption = "Brick-faced ramparts climbing the steep Yanshan ridge — Mutianyu, Great Wall", ImageUrl = Img("great-wall", 1), RefType = "site", RefId = Site("great-wall").Id },
            new GalleryItem { Caption = "Travertine radial vaults along the outer arcade — Colosseum, Rome", ImageUrl = Img("colosseum", 3), RefType = "site", RefId = Site("colosseum").Id },
            new GalleryItem { Caption = "Stepped Maya limestone masonry of El Castillo from the Ballcourt side — Chichen Itza, Mexico", ImageUrl = Img("chichen-itza", 3), RefType = "site", RefId = Site("chichen-itza").Id },
            new GalleryItem { Caption = "Gold-leaf pavilion mirrored in the Mirror Pond pine islets — Kinkaku-ji, Kyoto", ImageUrl = Img("kinkaku-ji", 1), RefType = "site", RefId = Site("kinkaku-ji").Id },
            new GalleryItem { Caption = "Andesite stupa bells looking toward the volcanic horizon — Borobudur, Java", ImageUrl = Img("borobudur", 1), RefType = "site", RefId = Site("borobudur").Id },
            new GalleryItem { Caption = "Stucco muqarnas arches surrounding the Court of the Lions — Alhambra, Granada", ImageUrl = Img("alhambra", 1), RefType = "site", RefId = Site("alhambra").Id },
            new GalleryItem { Caption = "Volcanic tuff moai aligned along the coastal ahu platform — Rapa Nui, Chile", ImageUrl = Img("rapa-nui", 1), RefType = "site", RefId = Site("rapa-nui").Id },
            new GalleryItem { Caption = "Brickwater gardens leading up to the sheer Lion Rock face — Sigiriya, Sri Lanka", ImageUrl = Img("sigiriya", 1), RefType = "site", RefId = Site("sigiriya").Id },

            new GalleryItem { Caption = "Conducted walk: participants tracing the east-face reliefs above the mist — Borobudur Sunrise Walk", ImageUrl = "/images/events/borobudur-sunrise-walk.jpg", RefType = "event", RefId = events.First(e => e.Slug == "borobudur-sunrise-walk").Id },
            new GalleryItem { Caption = "Conducted walk: stone gallery circuit along the upper lotus terraces — Borobudur Sunrise Walk", ImageUrl = Img("borobudur", 3), RefType = "event", RefId = events.First(e => e.Slug == "borobudur-sunrise-walk").Id },
            new GalleryItem { Caption = "Conducted programme: Nasrid courtyard illuminated after closing hours — Alhambra Night Tour", ImageUrl = "/images/events/alhambra-night-tour.jpg", RefType = "event", RefId = events.First(e => e.Slug == "alhambra-night-tour").Id },
            new GalleryItem { Caption = "Conducted programme: carved plasterwork and lantern shadow study — Alhambra Night Tour", ImageUrl = Img("alhambra", 3), RefType = "event", RefId = events.First(e => e.Slug == "alhambra-night-tour").Id },
            new GalleryItem { Caption = "Conducted walk: beacon watchtowers along the knife-edge ridge — Ming Wall Walk", ImageUrl = "/images/events/ming-wall-walk.jpg", RefType = "event", RefId = events.First(e => e.Slug == "ming-wall-walk").Id },
            new GalleryItem { Caption = "Conducted walk: parapet crenellations overlooking the northern pass — Ming Wall Walk", ImageUrl = Img("great-wall", 3), RefType = "event", RefId = events.First(e => e.Slug == "ming-wall-walk").Id }
        };

        // 11. The six "About us" pages, with exactly the sub-link names of the brief.
        var aboutPages = new[]
        {
            new AboutPage { Slug = "what-we-do", Title = "What we do", HeroImage = "/images/about/what-we-do.jpg", Content = "We plan and run heritage programmes — walks, talks and exhibitions — at sites across the world, working with the local site authorities on access and timing. Nothing runs without their agreement, and nothing runs without someone who knows the ground.\n\nEvery programme is led by a guide or a researcher who can explain what survives and why it matters: a dawn gallery at Angkor, the hypogeum of the Colosseum after the gates close, the serpent shadow at Chichen Itza on the equinox.\n\nWhat we publish follows the same rule. Each site page carries the documented facts — dates, dimensions, inscriptions — beside the legends that communities actually tell.\n\nBoth are labelled for what they are, because both are true in different ways: one to the archaeologists, one to the people who live with the site." },
            new AboutPage { Slug = "mission", Title = "Our mission", HeroImage = "/images/about/mission.jpg", Content = "We make heritage sites legible: what survives, what it means, and when you can see it.\n\nA visit should be informed, not just photographed. So we publish the facts first — measured, dated, sourced — and then the stories, clearly marked as stories.\n\nWe keep the two apart on purpose. The facts tell you what is standing in front of you; the stories tell you how it was remembered. A place deserves both, and a visitor deserves to know which is which.\n\nWe work only with sites that are open to the public, and only with the authorities that keep them so." },
            new AboutPage { Slug = "team", Title = "Our team", HeroImage = "/images/about/team.jpg", Content = "Six guides and two researchers plan and lead everything we do. We are small on purpose: every programme gets someone who knows the site personally, not a script.\n\nThe guides are site specialists — long-resident, locally licensed, and fluent in the archaeology of their own ground: Sophal at Angkor, Nawaf at Petra, Rosa at Machu Picchu, Kenji in Kyoto, Elif across Ephesus and Topkapı, and Diego in Yucatán.\n\nThe researchers — Amara and Tom — verify every fact we publish before it goes up. If a number is on this site, one of them has checked it." },
            new AboutPage { Slug = "achievements", Title = "Our achievements", HeroImage = "/images/about/achievements.jpg", Content = "Since 2019 we have delivered 64 walks, 12 exhibitions and 9 talks, all with site partners. Every number below is one we can point to a date for.\n\nThe early years were small: 7 walks at 3 sites in 2019. Programmes paused in 2021, but the research never did. In 2023 the exhibitions programme began, with the Parthenon casts at the Acropolis Museum.\n\n2025 was our busiest season yet, with 21 walks.\n\nEvery site on this website now has its own page of documented history, architecture and cultural background, with photographs and film made at the place itself." },
            new AboutPage { Slug = "supporters", Title = "Our supporters", HeroImage = "/images/about/supporters.jpg", Content = "The programmes are funded by member contributions and supported in kind by our site partners. Between them, they cover everything a programme needs.\n\nMembers fund the guiding and the research. Site partners provide the parts no tour company can buy: access, timing and conservation clearance.\n\nWe take no commission on tickets or travel. What you pay to enter a site goes to the site.\n\nRegistered members record their interest in any announced programme, and those interest numbers decide how often a programme runs. Interest is how a one-off becomes a fixture." },
            new AboutPage { Slug = "read-about-us", Title = "Read About us", HeroImage = "/images/about/read-about-us.jpg", Content = "HeritageTrail began in 2019 as a small walking group and grew into a cross-border programme organisation. The name comes from the trails our guides follow at each site.\n\nThe first walk was Angkor at dawn: twelve visitors and one guide. The first talk grew out of a question asked at its end — why does the temple face west?\n\nFinding the answer became our method: check the record, then tell the story honestly.\n\nToday that method runs across eighteen sites on five continents, and the question at the end of every walk still writes the next programme." }
        };

        // 12. The office details for the "Contact Us" page.
        var contact = new ContactInfo
        {
            Address = "HeritageTrail, 12 Heritage Lane, London",
            Phone = "+44 20 7946 0018",
            Email = "hello@heritagetrail.org",
            Note = "Office hours: Mon–Fri 09:00–17:00."
        };

        static BsonArray Rows<T>(IEnumerable<T> items) => new(items.Select(item => item.ToBsonDocument()));
        var batch = new BsonDocument
        {
            { "_id", "initial" }, { "users", Rows(users) }, { "categories", Rows(categories) },
            { "sites", Rows(sites) }, { "events", Rows(events) }, { "gallery", Rows(gallery) },
            { "aboutPages", Rows(aboutPages) }, { "contactInfos", Rows(new[] { contact }) }
        };
        await pending.InsertOneAsync(batch);
        await ApplyAsync(db, batch);
        logger.LogInformation("Seed complete: {Sites} sites, {Events} events", sites.Length, events.Length);
    }

    // Replaying an acknowledged write must never overwrite a row or orphan an image.
    private static async Task ApplyAsync(MongoContext db, BsonDocument batch)
    {
        foreach (var name in new[] { "categories", "sites", "events", "gallery", "aboutPages", "contactInfos", "users" })
        {
            var target = db.Database.GetCollection<BsonDocument>(name);
            var writes = batch[name].AsBsonArray.Select(item =>
                new UpdateOneModel<BsonDocument>(new BsonDocument("_id", item["_id"]),
                    new BsonDocument("$setOnInsert", item.AsBsonDocument)) { IsUpsert = true });
            await target.BulkWriteAsync(writes);
        }
        await db.Database.GetCollection<BsonDocument>("pendingSeed")
            .DeleteOneAsync(new BsonDocument("_id", batch["_id"]));
    }
}
