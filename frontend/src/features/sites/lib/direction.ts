import type { Site } from '@/lib/api/contracts';
import { coverImage } from './cover-image';

type Direction = {
  ink: string;
  paper: string;
  focus: string;
  mobile?: string;
  // Seed photograph numbers in reading order. Replacements retain their API order.
  photos: [number, string][];
  titles: [string, string, string];
  mark?: string;
};

// Line drawings use a 72-unit square centred on the seal.
const directions: Record<string, Direction> = {
  'alhambra': {
    ink: '#273b30', paper: '#f6f0e4',
    focus: '49% 62%', mobile: '32% 50%',
    mark: 'M-30 25h60v-43h-8v5h-7v-5H7v5H-7v-5h-8v5h-7v-5h-8zM-19 25V5Q-19-3-14-5Q-9-3-9 5v20M-5 25V1Q-5-7 0-9Q5-7 5 1v24M9 25V5Q9-3 14-5Q19-3 19 5v20',
    photos: [
      [1, 'Granada’s hilltop palaces in golden light against the mountains'],
      [2, 'Outlines of old rooms within the citadel walls'],
      [3, 'Carved stucco above a line of columns in the afternoon sun'],
      [0, 'Fortress towers rising above the trees on Sabika hill'],
    ],
    titles: ['A city behind red walls', 'Light on carved plaster', 'Poetry on the walls'],
  },
  'angkor-wat': {
    ink: '#27392d', paper: '#f2ecda',
    focus: '51% 40%',
    photos: [
      [0, 'The towers of Angkor Wat reflected in the water'],
      [3, 'The temple grounds seen from a shaded opening'],
      [2, 'A stone gateway and long gallery around a courtyard'],
      [4, 'A naga and guardian lion on the causeway at Angkor Wat'],
    ],
    titles: ['A temple for Vishnu', 'Across the moat', 'A living monastery'],
    mark: 'M-35 21h70M-32 16h64M-28 16V4l6-18 6 18v12M-10 16V-3L0-31 10-3v19M16 16V4l6-18 6 18v12M-8-6H8M-6-13H6M-4 16V5a4 4 0 0 1 8 0v11M-26 26h52M-18 31h36',
  },
  petra: {
    ink: '#642f24', paper: '#f7e5d3',
    focus: '50% 24%',
    photos: [
      [2, 'Two tiers of columns carved into the sandstone at Petra'],
      [3, 'Camels beneath the tombs of Petra'],
      [1, 'Rock-cut tombs at the base of the cliff'],
      [0, 'A broad sweep of pale sandstone hills'],
    ],
    titles: ['Caravans through Raqmu', 'Cut into the cliff', 'Home to the Bdoul'],
    mark: 'M-30 27h60M-26 22h52M-26-1h52L0-13zM-28 4h56M-22 4v18m6 0V4m9 0v18m14 0V4m9 0v18m6 0V4M-8-13v-8l8-6 8 6v8M0-27v-7M-23-12v-10l10 6m36 4v-10l-10 6',
  },
  'machu-picchu': {
    ink: '#183b3b', paper: '#edf1e9',
    focus: '46% 27%', mobile: '42% 45%',
    photos: [
      [0, 'Machu Picchu in a shaft of sunlight below the peaks'],
      [3, 'A stone path descending towards the ruins'],
      [2, 'Inca buildings following the crest of the ridge'],
      [1, 'Clouds over the mountain and terraces'],
    ],
    titles: ['An estate in the clouds', 'Granite without mortar', 'Beyond the terraces'],
    mark: 'M-35 13l14-23 8 7L2-29l11 21 6-4 16 25M-30 17h26l10-16 18 16h6M-24 22h29l5-5h14M-17 27h34M-10 4l-5 9M3-20l-5 13',
  },
  'taj-mahal': {
    ink: '#45394c', paper: '#faf3ee',
    focus: '50% 19%',
    photos: [
      [3, 'The Taj Mahal reflected in the long garden pool'],
      [1, 'A red sandstone building facing a paved courtyard'],
      [2, 'Bands of decoration around a pointed arch'],
      [0, 'The marble dome between four minarets'],
    ],
    titles: ['For Mumtaz Mahal', 'An axis in marble', 'Beneath the cenotaphs'],
    mark: 'M-34 24h68M-28 24v-35m-3 5h6m53 30v-35m-3 5h6M-19 24V2h38v22M-12 2C-22-14-4-16 0-24 4-16 22-14 12 2M0-24v-9M-6 24V14l6-6 6 6v10M-26 29h52',
  },
  'great-wall': {
    ink: '#3f4539', paper: '#f3efe1',
    focus: '70% 42%', mobile: '72% 50%',
    photos: [
      [0, 'The Great Wall following a bare mountain ridge'],
      [1, 'Misty hills beyond the outer wall'],
      [2, 'A walkway between brick parapets'],
      [3, 'A watchtower on the forested ridge'],
    ],
    titles: ['A frontier takes shape', 'Over the ridgelines', 'The vanishing wall'],
    mark: 'M-34 8l20-25 11 9 12-15 25 27M-30 23Q-10 1 12 9T23-5M-22 28Q-9 9 11 15T30 0M-8 5V-8h4v4h5v-4h5V6M-10 23l10-6 15 3',
  },
  'forbidden-city': {
    ink: '#70271f', paper: '#f8edd8',
    focus: '50% 48%', mobile: '50% 50%',
    photos: [
      [4, 'The Hall of Supreme Harmony above its marble terraces'],
      [0, 'Visitors crossing a broad courtyard towards the palace'],
      [3, 'Glazed tiles and a white stone balustrade'],
      [1, 'A bronze tortoise in front of a palace roof'],
    ],
    titles: ['A capital moves north', 'Under imperial roofs', 'The palace opens'],
    mark: 'M-35 25h70M-29 20h58M-22 20V3m9 17V3m13 17V3m13 17V3m9 17V3M-33-4Q-19-1-12-15h24Q19-1 33-4L25 3h-50ZM-21-12Q-11-15-7-23H7Q11-15 21-12M0-23v-6M-30 29h60',
  },
  'topkapi-palace': {
    ink: '#123d42', paper: '#f0eee0',
    focus: '37% 55%', mobile: '18% 52%',
    photos: [
      [3, 'Painted ceiling and striped arches of a palace arcade'],
      [2, 'Low seats and patterned fabrics beneath a row of windows'],
      [4, 'Arcades around the Third Courtyard of Topkapı Palace'],
      [0, 'Gilded decoration on a historic pistol'],
    ],
    titles: ['Above the Bosphorus', 'A chain of courtyards', 'The palace collections'],
    mark: 'M-29 26h58M-24 22V-3Q-24-19 0-27Q24-19 24-3v25M-24-2h48M-16 22V6Q-8-6 0 6Q8-6 16 6v16M0 6v16M0-27v-7M-10-15h20',
  },
  'acropolis-museum': {
    ink: '#1e313e', paper: '#f1f3f2',
    focus: '52% 50%', mobile: '54% 50%',
    photos: [
      [2, 'The Acropolis framed by the museum’s glass walls'],
      [0, 'The museum surrounded by the neighbourhoods of Athens'],
      [3, 'The temples on the rock opposite the museum'],
      [1, 'Pottery arranged on glass shelves'],
    ],
    titles: ['Outgrowing the rock', 'A city under glass', 'The missing marbles'],
    mark: 'M-31 24h62M-25 19h50M-29-17l55-9 4 16-55 9zM-24 4h48v6h-48zM-20 10v9m12-9v9m16-9v9m12-9v9M-16-19l3 15M-4-21l3 15M9-22l3 15',
  },
  colosseum: {
    ink: '#3d2d31', paper: '#f4e9dc',
    focus: '33% 50%',
    photos: [
      [0, 'Light shining through the arches of the Colosseum at dusk'],
      [1, 'The curved outer wall seen through trees'],
      [3, 'Successive tiers of arches seen from below'],
      [2, 'Visitors in the square outside the amphitheatre'],
    ],
    titles: ['From lake to arena', 'An ellipse of arches', 'Rome after the games'],
    mark: 'M-31 22V-12Q-6-29 20-22V-9l11 3v28zM-31 9Q0-3 31 9M-31-1Q-6-15 20-10M-23 22V14a4 4 0 0 1 8 0v8M-4 22V11a4 4 0 0 1 8 0v11M15 22V14a4 4 0 0 1 8 0v8M-23 3v-6m9 3v-7M-4-2v-6M6-2v-6M16 0v-6',
  },
  'chichen-itza': {
    ink: '#344728', paper: '#f7f1de',
    focus: '46% 24%',
    photos: [
      [1, 'The steep stairway of El Castillo'],
      [2, 'A stone building silhouetted against the evening sky'],
      [0, 'Wide steps and carved stone at Chichen Itza'],
      [3, 'Visitors looking at ruins among the trees'],
    ],
    titles: ['At the mouth of the well', 'Roads of the Maya', 'Around El Castillo'],
    mark: 'M-35 22h70M-32 22v-8h6V6h6v-8h5v-8h5v-11h20v11h5v8h5v8h6v8h6v8M-9 22l6-32h6l6 32M-14-10h28M-13-25h26M-4-3h8M-6 4H6M-7 11H7M-8 17H8',
  },
  giza: {
    ink: '#553922', paper: '#f7edda',
    focus: '57% 52%', mobile: '54% 50%',
    photos: [
      [0, 'Pyramids rising above the desert plateau'],
      [3, 'An archival view of excavations among the pyramids'],
      [1, 'Masonry courses near the base of a pyramid'],
      [2, 'A historical photograph of buildings below the pyramids'],
    ],
    titles: ['Three kings on the plateau', 'Limestone from the Nile', 'The pyramid fields'],
    mark: 'M-35 19h70M-33 19L-8-21 16 19M-8-21l-4 40M7 4l12-16 15 31M19-12l-2 31M-27 24h54M-17 29h34',
  },
  stonehenge: {
    ink: '#353b49', paper: '#eceee9',
    focus: '50% 55%',
    photos: [
      [0, 'A line of upright stones and lintels on the plain'],
      [3, 'The stone circle seen across the grass'],
      [2, 'A close view of two uprights supporting a lintel'],
      [1, 'The outer stones and the inner ring'],
    ],
    titles: ['Fifteen centuries of work', 'Joints in stone', 'Across the plain'],
    mark: 'M-34 19h68M-16 19l2-32h9l-2 32m13 0-1-32h10l2 32M-20-14v-8h40v8zM-31 19V-3h7v22m48 0V-3h7v22M-21 24h42M-10 29h20M0-27v-7m-13 7-4-5m30 5 4-5',
  },
  borobudur: {
    ink: '#303745', paper: '#f1ebe0',
    focus: '49% 45%',
    photos: [
      [1, 'Stupas silhouetted against mountains in the mist'],
      [2, 'Borobudur above the trees on the Kedu Plain'],
      [3, 'Diamond-shaped openings in the stone stupas'],
      [0, 'A passage between rows of bell-shaped stupas'],
    ],
    titles: ['Between two volcanoes', 'A mandala in stone', 'The Waisak procession'],
    mark: 'M-33 25h66M-26 19h52v6h-52zM-21 19Q-20-7-8-9h16Q20-7 21 19M-5-9l2-21h6l2 21M-12-9h24M0-4l5 7-5 7-5-7zM-11 4l4 6-4 6-4-6zM11 4l4 6-4 6-4-6z',
  },
  'kinkaku-ji': {
    ink: '#283e30', paper: '#f7f3e2',
    focus: '66% 55%', mobile: '74% 50%',
    photos: [
      [3, 'The Golden Pavilion beside the pond in Kyoto'],
      [4, 'The remains of the Golden Pavilion after the 1950 fire'],
      [2, 'A corner of the gold upper floors above the pond'],
      [0, 'The golden tiers against a wooded hillside'],
    ],
    titles: ['A shogun’s retreat', 'Two floors of gold', 'Inside Rokuon-ji'],
    mark: 'M-32 21h64M-20 21V9m40 12V9M-30 9h60l-14-8h-32zM-16 1v-8m32 8v-8M-24-7h48l-12-8h-24zM-12-15v-7m24 7v-7M-19-22h38L0-30zM-25 26h45M-13 31h23',
  },
  'rapa-nui': {
    ink: '#1c3c49', paper: '#f1ebdf',
    focus: '49% 47%', mobile: '65% 50%',
    photos: [
      [0, 'A row of moai on a raised stone platform'],
      [1, 'Moai on a grassy slope'],
      [2, 'A reclining stone figure in a rock recess'],
      [3, 'Restored stone houses at the ceremonial village of Orongo'],
    ],
    titles: ['Voyagers of the Pacific', 'Stone from Rano Raraku', 'Island life'],
    mark: 'M-25 23h50M-18 23l7-11-2-29 5-10 16 2 4 12-5 4L17 3l-7 1 2 10-5 3v6M-7-7l14-2M0 10h9M-25 29q6-4 12 0t12 0 12 0 12 0',
  },
  sigiriya: {
    ink: '#354222', paper: '#f4edda',
    focus: '44% 38%', mobile: '35% 50%',
    photos: [
      [0, 'Sigiriya rising out of the forest'],
      [3, 'The rock under a bank of cloud'],
      [2, 'A straight path through the gardens from high above'],
      [1, 'The stairway through the Lion Gate at Sigiriya'],
    ],
    titles: ['Kashyapa’s stronghold', 'Gardens to the summit', 'The climb today'],
    mark: 'M-34 21h68M-29 21l7-13 4-19 8-8h19l10 6 3 21 7 13M-12 21v-6h5V9h5V3h5v-6h4v-6M-9-19v-6H3v6M-24 27h48M-17 31h34',
  },
  ephesus: {
    ink: '#363f54', paper: '#f1ece1',
    focus: '52% 10%', mobile: '45% 50%',
    photos: [
      [0, 'The two-storey façade of the Library of Celsus'],
      [2, 'Rows of seats in the theatre of Ephesus'],
      [1, 'A carved relief above an arch'],
      [3, 'Brick arches beside the ruins'],
    ],
    titles: ['An Ionian harbour', 'Down Curetes Street', 'Unearthing Ephesus'],
    mark: 'M-30 26h60M-25 21h50M-25-2h50M-28-7h56M-21-2v23m6-23v23m11-23v23M4-2v23M15-2v23M21-2v23M-21-7v-10m12 10v-10M9-7v-10M21-7v-10M-28-17h56L0-28z',
  },
  'hue-imperial-city': {
    ink: '#64332d', paper: '#fbf1de', focus: '50% 54%', mobile: '35% 50%',
    photos: [
      [0, "Ngọ Môn and its roofed pavilion at Huế"],
      [1, "Bronze vessels in the courtyard of the Nine Dynastic Urns"],
      [2, "The decorated Hiển Nhơn Gate above the moat"],
      [3, "The furnished interior of Diên Thọ Palace"],
    ],
    titles: ["A capital on the Perfume River", "Three ways through a gate", "Life behind the screens"],
    mark: 'M-31 19h62v9h-62zM-30 15h60L21 8h-42zM-23 8v-9h46v9M-29-1l12-7h34l12 7zM-12-8v-9h24v9M-19-17l19-10 19 10zM-5 28v-5a5 5 0 0 1 10 0v5',
  },
  'himeji-castle': {
    ink: '#27404a', paper: '#f1f2ec', focus: '50% 25%', mobile: '34% 50%',
    photos: [
      [0, "The white keep above Himeji’s stone ramparts"],
      [1, "Himeji Castle against a line of wooded hills"],
      [2, "Layered gables above the stone base of the keep"],
      [3, "A view of Himeji through the trees"],
    ],
    titles: ["A hilltop stronghold", "The white heron", "Keeping the craft alive"],
    mark: 'M-31 25h62l-6-12h-50zM-22 13V3h44v10M-29 3l16-8h26l16 8zM-16-4v-9h32v9M-23-13l23-13 23 13zM-8-13v9M0-13v9M8-13v9M-10 4v7M0 4v7M10 4v7',
  },
  'itsukushima-shrine': {
    ink: '#873e2d', paper: '#f6eee2', focus: '50% 8%', mobile: '50% 50%',
    photos: [
      [0, "The great torii framing the shore at Itsukushima"],
      [1, "The view out to sea between the shrine corridors"],
      [2, "Vermilion framing beneath the sweeping shrine roof"],
      [3, "Boats decorated for the Kangen-sai ritual"],
    ],
    titles: ["The approach by sea", "A floor above the tide", "Music on the water"],
    mark: 'M-30-21Q0-14 30-21L26-14H-26zM-28-5h56v4h-56zM-15-14l-4 39h7l3-39M15-14l4 39h-7l-3-39M-3-14v9h6v-9M-29 30h58',
  },
  'bagan': {
    ink: '#663624', paper: '#f5e8d5', focus: '50% 74%', mobile: '35% 60%',
    photos: [
      [0, "Temples scattered across the Bagan plain"],
      [1, "Stepped brick terraces of Mingalazedi"],
      [2, "The gilded dome above Dhammayazika’s brickwork"],
      [3, "Gold bands on the Shwezigon stupa"],
    ],
    titles: ["A plain of shrines", "Circles and corners", "Gilding a stupa"],
    mark: 'M-29 26h58v-6h-58zM-23 20v-6h46v6M-19 14Q-8 3-8-9h16Q8 3 19 14M-10-9h20L0-29zM-6-16h12M-17 9h34',
  },
  'red-fort': {
    ink: '#79392e', paper: '#f9eddb', focus: '50% 45%',
    photos: [
      [0, "The red sandstone walls and towers of Delhi’s Red Fort"],
      [1, "The arcade of the Diwan-i-Am beyond its lawn"],
      [2, "Marble arches of the private audience hall"],
      [3, "Shops below the vaulted roof of Chhatta Chowk"],
    ],
    titles: ["A new Mughal capital", "Stone made delicate", "The covered bazaar"],
    mark: 'M-31 24h62V-7h-12v9h-38v-9h-12zM-31-7q6-23 12 0M19-7q6-23 12 0M-25-17v-6M25-17v-6M-8 24V11Q0 0 8 11v13M-30 7h60',
  },
  'amber-fort': {
    ink: '#71472e', paper: '#fff0d9', focus: '52% 48%',
    photos: [
      [0, "The hillside palace above Maota Lake"],
      [1, "An arch overlooking the palace courtyard at Amer"],
      [2, "Painted arches and screened upper windows of Ganesh Pol"],
      [3, "Mirror mosaics on the ceiling of the Sheesh Mahal"],
    ],
    titles: ["An older capital", "Through Ganesh Pol", "A room of reflections"],
    mark: 'M-27 24h54v-39h-54zM-19 24V1Q0-23 19 1v23M-10 24V6Q0-6 10 6v18M-31-15h62M-12-15q12-25 24 0M-22-8h3M19-8h3',
  },
  'palace-of-versailles': {
    ink: '#62452a', paper: '#f7f0db', focus: '50% 34%', mobile: '49% 50%',
    photos: [
      [0, "Versailles and its radiating avenues seen from above"],
      [1, "Gilded details around the Royal Courtyard"],
      [2, "The vaulted ceiling and upper colonnade of the Royal Chapel"],
      [3, "The curved balconies of the Royal Opera"],
    ],
    titles: ["From lodge to court", "Two levels of worship", "An opera in wood"],
    mark: 'M-31 20h62v-29h-18v-6h-26v6h-18zM-17-15l17-10 17 10zM-30 0h60M-23 5v11M-16 5v11M-7-8v28M0-8v28M7-8v28M16 5v11M23 5v11M-33 26h66',
  },
  'mont-saint-michel': {
    ink: '#35495a', paper: '#f4f0e6', focus: '50% 48%',
    photos: [
      [0, "The abbey and village rising above the bay at sunrise"],
      [1, "The tidal flats surrounding Mont-Saint-Michel"],
      [2, "Paired ranks of columns in the abbey cloister"],
      [3, "The stone buildings of the mount seen from its approach"],
    ],
    titles: ["A rock in the bay", "A garden in the sky", "The pilgrims’ street"],
    mark: 'M-31 24l8-12h6V2h7v-14h7l3-19 3 19h5v7h6v15h7l10 14zM-18 12h36M-9 2H9M-4 24v-6a4 4 0 0 1 8 0v6M-30 29h60',
  },
  'hagia-sophia': {
    ink: '#483847', paper: '#f5eadb', focus: '50% 50%',
    photos: [
      [0, "The dome and minarets of Hagia Sophia"],
      [1, "Carved capitals below the decorated arches"],
      [2, "Windows around the foot of the central dome"],
      [3, "A monumental calligraphic roundel inside Hagia Sophia"],
    ],
    titles: ["Justinian’s church", "A dome on four arches", "Writing at the scale of a wall"],
    mark: 'M-31 21h62M-26 21V-19l3-9 3 9v40M20 21v-40l3-9 3 9v40M-17 21V-2h34v23M-17-2a17 17 0 0 1 34 0M-9 21V9a9 9 0 0 1 18 0v12M0-19v-7',
  },
  'tower-of-london': {
    ink: '#48494d', paper: '#f6efe3', focus: '50% 48%',
    photos: [
      [0, "The concentric walls of the Tower beside the Thames"],
      [1, "Pale stone and turrets of the White Tower"],
      [2, "The arcade of St John’s Chapel"],
      [3, "Timber-framed houses around Tower Green"],
    ],
    titles: ["William’s keep", "A chapel within a fortress", "Life inside the walls"],
    mark: 'M-25 25v-45h4v5h5v-5h4v13h24v-13h4v5h5v-5h4v45zM-12-7v32M12-7v32M-6 25v-9a6 6 0 0 1 12 0v9M-20-5v5M20-5v5M-6 0v5M6 0v5',
  },
  'teotihuacan': {
    ink: '#803e2c', paper: '#f7e6ca', focus: '50% 60%', mobile: '53% 52%',
    photos: [
      [0, "The pyramids of Teotihuacan against the valley"],
      [1, "The Pyramid of the Moon at the end of the avenue"],
      [2, "Reconstruction of the Temple of the Feathered Serpent façade"],
      [3, "Reproduction of a painted mural from Teotihuacan"],
    ],
    titles: ["A city on a grid", "The feathered serpent", "Colour on plaster"],
    mark: 'M-31 23v-7h7V8h7V0h7v-8h20v8h7v8h7v8h7v7zM-7-8v-9H7v9M-8 23l5-31M8 23L3-8M-5 4H5M-6 10H6M-7 16H7M-33 28h66',
  },
  'abu-simbel': {
    ink: '#784425', paper: '#faecd2', focus: '47% 54%', mobile: '24% 50%',
    photos: [
      [0, "The two rock-cut temples of Abu Simbel"],
      [1, "A crane lifting part of a royal colossus during relocation"],
      [2, "Fallen pieces of a colossus at the Great Temple"],
      [3, "The standing figures of Ramesses and Nefertari on the Small Temple"],
    ],
    titles: ["A cliff moved in pieces", "Four seated kings", "Nefertari beside the king"],
    mark: 'M-30 24l5-44h50l5 44zM-6 24V6H6v18M-22 2h11v16h-11zM11 2h11v16H11zM-21 2v-8a4 4 0 0 1 8 0v8M13 2v-8a4 4 0 0 1 8 0v8M-24-15h48',
  },
  'british-museum': {
    ink: '#284852', paper: '#eef2eb', focus: '48% 47%',
    photos: [
      [0, "The colonnaded entrance of the British Museum"],
      [1, "An early printed admission ticket"],
      [2, "The Reading Room beneath the lattice roof of the Great Court"],
      [3, "The Duveen Gallery in the 1980s"],
    ],
    titles: ["An appointment to visit", "A roof of triangles", "Who tells the story?"],
    mark: 'M-30-12L0-25l30 13zM-28-7h56M-24-7v25M-14-7v25M-5-7v25M5-7v25M14-7v25M24-7v25M-28 18h56M-31 24h62',
  },
  'schonbrunn-palace': {
    ink: '#655726', paper: '#faf2d6', focus: '50% 46%',
    photos: [
      [0, "The garden façade of Schönbrunn and the city beyond"],
      [1, "Georg Matthäus Vischer’s engraving of the estate in 1672"],
      [2, "The Neptune Fountain below the Gloriette"],
      [3, "The deliberately broken arches of the Roman Ruin"],
    ],
    titles: ["A summer residence", "An axis through the gardens", "Building a ruin"],
    mark: 'M-30 20v-26h18v-7h24v7h18v26zM-16-13l16-10 16 10zM-12-6v26M12-6v26M-23 1v5M23 1v5M-5 20v-9a5 5 0 0 1 10 0v9M-32 25h64',
  },
};

const fallback: Direction = {
  ink: '#273b30', paper: '#f6f0e4',
  focus: '50% 50%', photos: [], titles: ['History', 'Architecture', 'Culture'],
};

export function artDirection(site: Site) {
  const art = Object.hasOwn(directions, site.slug) ? directions[site.slug] : fallback;
  const captions = new Map(art.photos.map(([i, alt]) => [`/images/sites/${site.slug}/img${i}.jpg`, alt]));
  const preferred = Array.from(captions.keys());
  const available = preferred.filter(src => site.images.includes(src));
  const original = !!preferred[0] && site.images.includes(preferred[0]);
  const cover = original ? preferred[0] : coverImage(site);
  const rest = [...new Set([...available, ...site.images])].filter(src => src !== cover);
  return { art, cover, rest, captions, original };
}
