using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// What an everyday object is for (功能槽). Every era draws its own functional equivalent of the same slot, so a
    /// primal camp still has a "communicator" (a signal drum) and a future city still has a "hoe" (a powered tiller).
    /// </summary>
    /// <remarks>
    /// REQ: docs/design/everyday-objects-catalog.md. Pre: none. Post: stable values (they salt the look stream and
    /// index the part library); append only, never renumber. Side effects: none.
    /// </remarks>
    public enum ObjectFunction
    {
        Hoe = 0, Sickle = 1, Shovel = 2, Pitchfork = 3, Pickaxe = 4, Hammer = 5, Saw = 6, Hatchet = 7,
        FishingRod = 8, FishingNet = 9, Chisel = 10, Wrench = 11, Broom = 12, Spindle = 13, SewingKit = 14, Brush = 15,
        WalkingStaff = 16,

        Loom = 17, Forge = 18, Anvil = 19, Millstone = 20, Press = 21, Kiln = 22, WindPump = 23, Crane = 24,
        PrintingPress = 25, Still = 26, Generator = 27, SewingMachine = 28, Automaton = 29, Drill = 30,

        Cart = 31, Sled = 32, Boat = 33, Minecart = 34, SteamCar = 35, Airship = 36, Wheelbarrow = 37, Palanquin = 38,

        Book = 39, Scroll = 40, Ledger = 41, Map = 42, Letter = 43, Newspaper = 44, Notice = 45,

        Communicator = 46, Terminal = 47, Camera = 48, AudioPlayer = 49, GameConsole = 50, Calculator = 51,
        Timepiece = 52, Navigator = 53, Spyglass = 54, Radio = 55, Display = 56, Spectacles = 57,

        Scale = 58, Microscope = 59, AlchemySet = 60,

        Barrel = 61, Crate = 62, Sack = 63, Basket = 64, Jar = 65, Bucket = 66, Backpack = 67, Creel = 68,
        Quiver = 69, Strongbox = 70,

        Pot = 71, Teaset = 72, Tableware = 73, Mortar = 74, Stove = 75,

        Torch = 76, Lantern = 77, Candlestand = 78, Streetlamp = 79, Headlamp = 80,

        Table = 81, Chair = 82, Shelf = 83, Stall = 84, Workbench = 85, Signboard = 86,

        Lute = 87, Drum = 88, Flute = 89, Horn = 90, Keyboard = 91, MusicBox = 92,

        Doll = 93, BoardGame = 94, Ball = 95, Kite = 96,

        MedKit = 97,

        Censer = 98, PrayerBeads = 99, Altar = 100, Bell = 101, Idol = 102, Banner = 103, Mask = 104,
    }

    /// <summary>Catalogue grouping (目錄分組): drives ornament baseline and which sites stock the object.</summary>
    /// <remarks>REQ: everyday-objects-catalog.md. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum ObjectGroup
    {
        Tool = 0, Machine = 1, Vehicle = 2, Record = 3, Device = 4, Science = 5, Container = 6, Kitchen = 7,
        Light = 8, Furniture = 9, Music = 10, Play = 11, Medical = 12, Ritual = 13,
    }

    /// <summary>Part layout shared by every part kit (forge-baked bases now, hand-made parts later).</summary>
    /// <remarks>REQ: everyday-objects.md#部件槽. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum ObjectFamily
    {
        Hafted = 0, Device = 1, Document = 2, Vessel = 3, Lamp = 4, Furniture = 5, Machine = 6, Vehicle = 7,
        Figure = 8, Soft = 9,
    }

    /// <summary>The look axis a part slot's base shapes are ordered by (Q-A44).</summary>
    /// <remarks>REQ: everyday-objects.md#部件槽. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum ObjectSlotAxis
    {
        /// <summary>Structural part: v0 boxy … v5 full and rounded.</summary>
        Roundness = 0,

        /// <summary>Trim part: v0 plain … v5 most relief.</summary>
        Ornament = 1,
    }

    /// <summary>Where an object may appear (用途).</summary>
    /// <remarks>REQ: everyday-objects.md#範圍. Pre: none. Post: flag values stable. Side effects: none.</remarks>
    [Flags]
    public enum ObjectUse
    {
        None = 0,

        /// <summary>Held or worn by a resident as a profession prop.</summary>
        Carried = 1,

        /// <summary>Placed in a settlement (stall, doorstep, workshop yard, street).</summary>
        Scene = 2,

        /// <summary>Placed along dungeon and ruin walls.</summary>
        Dungeon = 4,
    }

    /// <summary>Kind of settlement spot that is dressed with objects (擺設點).</summary>
    /// <remarks>REQ: everyday-objects.md#擺設點. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum ObjectSite
    {
        Stall = 0, Workshop = 1, Home = 2, Street = 3, Field = 4, Dock = 5, Mine = 6, Shrine = 7, Dungeon = 8,
    }

    /// <summary>One catalogue row.</summary>
    /// <remarks>Pre: built by <see cref="ObjectCatalog"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct ObjectEntry
    {
        internal ObjectEntry(ObjectFunction function, ObjectGroup group, ObjectFamily family, ObjectUse uses, NpcRole[] roles)
        {
            Function = function;
            Group = group;
            Family = family;
            Uses = uses;
            Roles = Array.AsReadOnly(roles);
        }

        /// <summary>Function slot.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public ObjectFunction Function { get; }

        /// <summary>Catalogue group.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public ObjectGroup Group { get; }

        /// <summary>Part layout.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public ObjectFamily Family { get; }

        /// <summary>Where it may appear.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public ObjectUse Uses { get; }

        /// <summary>Professions that use it (carry it when <see cref="Uses"/> has Carried; stock their sites otherwise).</summary>
        /// <remarks>Pre: none. Post: non-null, possibly empty. Side effects: none.</remarks>
        public IReadOnlyList<NpcRole> Roles { get; }
    }

    /// <summary>The everyday-object catalogue and its lookups.</summary>
    /// <remarks>
    /// REQ: docs/design/everyday-objects-catalog.md. The table lives in code rather than Data/ because it is
    /// presentation-only, never saved or sent over the network, and every row is bound to part-kit slots.
    /// Pre: none. Post: pure; lists are cached and read-only. Side effects: none.
    /// </remarks>
    public static class ObjectCatalog
    {
        private const ObjectUse C = ObjectUse.Carried;
        private const ObjectUse S = ObjectUse.Scene;
        private const ObjectUse D = ObjectUse.Dungeon;
        private const ObjectUse CS = C | S;
        private const ObjectUse SD = S | D;
        private const ObjectUse CSD = C | S | D;

        private static readonly ObjectEntry[] Entries = Build();
        private static readonly IReadOnlyList<ObjectFunction>[] CarriedByRole = BuildCarried();
        private static readonly IReadOnlyList<ObjectFunction>[] StockBySite = BuildSites();

        /// <summary>Number of function slots.</summary>
        /// <remarks>Pre: none. Post: equals the ObjectFunction member count. Side effects: none.</remarks>
        public static int Count => Entries.Length;

        /// <summary>Catalogue row of <paramref name="function"/>.</summary>
        /// <remarks>Pre: function defined. Post: row whose Function equals the argument. Side effects: none.</remarks>
        public static ObjectEntry Get(ObjectFunction function)
        {
            Contract.Requires(Enum.IsDefined(typeof(ObjectFunction), function), "function must be defined");
            return Entries[(int)function];
        }

        /// <summary>Number of part slots of <paramref name="family"/>.</summary>
        /// <remarks>REQ: everyday-objects.md#部件槽. Pre: family defined. Post: in [3, 5]. Side effects: none.</remarks>
        public static int SlotCount(ObjectFamily family)
        {
            Contract.Requires(Enum.IsDefined(typeof(ObjectFamily), family), "family must be defined");
            switch (family)
            {
                case ObjectFamily.Device:
                case ObjectFamily.Machine:
                case ObjectFamily.Vehicle:
                    return 5;
                case ObjectFamily.Figure:
                case ObjectFamily.Soft:
                    return 3;
                default:
                    return 4;
            }
        }

        // REQ: everyday-objects.md#部件槽 (Q-A44) — structural slots follow Roundness, trim slots follow Ornament. Must
        // match forge tools/object-kit/kit_lib.py SLOT_AXIS: the forge sorts each slot's six variants by the same axis.
        private static readonly ObjectSlotAxis[][] Axes =
        {
            new[] { ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament, ObjectSlotAxis.Ornament },
            new[] { ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament, ObjectSlotAxis.Ornament, ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament },
            new[] { ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament, ObjectSlotAxis.Ornament },
            new[] { ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament },
            new[] { ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament },
            new[] { ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament, ObjectSlotAxis.Ornament },
            new[] { ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament, ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament },
            new[] { ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament, ObjectSlotAxis.Ornament },
            new[] { ObjectSlotAxis.Roundness, ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament },
            new[] { ObjectSlotAxis.Roundness, ObjectSlotAxis.Ornament, ObjectSlotAxis.Ornament },
        };

        /// <summary>Which look axis orders the base shapes of one part slot (Q-A44).</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#部件槽. Pre: family defined; slot in [0, SlotCount(family)).
        /// Post: the forge's variant v0 … v5 of this slot run from least to most of the returned axis. Side effects: none.
        /// </remarks>
        public static ObjectSlotAxis SlotAxis(ObjectFamily family, int slot)
        {
            Contract.Requires(Enum.IsDefined(typeof(ObjectFamily), family), "family must be defined");
            Contract.Requires(slot >= 0 && slot < SlotCount(family), "slot must be in range");
            return Axes[(int)family][slot];
        }

        /// <summary>The outermost slot a badly damaged object may lose entirely (Q-A43), or −1 when none may go.</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#部件槽. Pre: family defined.
        /// Post: −1 for Lamp (its mount is often the base it stands on); else a slot in [0, SlotCount(family)) whose
        ///       loss leaves the rest standing: butt, attachment, page edge, handle, trim or top. Side effects: none.
        /// </remarks>
        public static int EndSlot(ObjectFamily family)
        {
            Contract.Requires(Enum.IsDefined(typeof(ObjectFamily), family), "family must be defined");
            return family switch
            {
                ObjectFamily.Hafted => 3,
                ObjectFamily.Device => 4,
                ObjectFamily.Document => 3,
                ObjectFamily.Vessel => 2,
                ObjectFamily.Lamp => -1,
                ObjectFamily.Furniture => 3,
                ObjectFamily.Machine => 4,
                ObjectFamily.Vehicle => 4,
                _ => 2,
            };
        }

        /// <summary>Profession props a resident of <paramref name="role"/> may carry.</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#NPC-職業道具. Pre: role defined.
        /// Post: non-empty for every role (None = children and the idle: toys and pastimes); catalogue order. Side effects: none.
        /// </remarks>
        public static IReadOnlyList<ObjectFunction> CarriedBy(NpcRole role)
        {
            Contract.Requires(Enum.IsDefined(typeof(NpcRole), role), "role must be defined");
            return CarriedByRole[(int)role];
        }

        /// <summary>Objects that may dress <paramref name="site"/>.</summary>
        /// <remarks>REQ: everyday-objects.md#擺設點. Pre: site defined. Post: non-empty; catalogue order. Side effects: none.</remarks>
        public static IReadOnlyList<ObjectFunction> StockFor(ObjectSite site)
        {
            Contract.Requires(Enum.IsDefined(typeof(ObjectSite), site), "site must be defined");
            return StockBySite[(int)site];
        }

        private static ObjectEntry[] Build()
        {
            const NpcRole None = NpcRole.None, Farmer = NpcRole.Farmer, Forager = NpcRole.Forager, Fisher = NpcRole.Fisher,
                Miner = NpcRole.Miner, Artisan = NpcRole.Artisan, Merchant = NpcRole.Merchant, Guard = NpcRole.Guard,
                Scholar = NpcRole.Scholar, Cleric = NpcRole.Cleric, Healer = NpcRole.Healer, Laborer = NpcRole.Laborer,
                Performer = NpcRole.Performer, Leader = NpcRole.Leader;
            const ObjectGroup Tool = ObjectGroup.Tool, Mach = ObjectGroup.Machine, Veh = ObjectGroup.Vehicle,
                Rec = ObjectGroup.Record, Dev = ObjectGroup.Device, Sci = ObjectGroup.Science, Cont = ObjectGroup.Container,
                Kit = ObjectGroup.Kitchen, Lit = ObjectGroup.Light, Furn = ObjectGroup.Furniture, Mus = ObjectGroup.Music,
                Play = ObjectGroup.Play, Med = ObjectGroup.Medical, Rit = ObjectGroup.Ritual;
            const ObjectFamily H = ObjectFamily.Hafted, Dv = ObjectFamily.Device, Doc = ObjectFamily.Document,
                V = ObjectFamily.Vessel, L = ObjectFamily.Lamp, F = ObjectFamily.Furniture, M = ObjectFamily.Machine,
                Vh = ObjectFamily.Vehicle, Fig = ObjectFamily.Figure, Sf = ObjectFamily.Soft;

            var rows = new List<ObjectEntry>(105);
            void Add(ObjectFunction fn, ObjectGroup g, ObjectFamily f, ObjectUse u, params NpcRole[] r)
            {
                // Row index must equal the enum value: lookups index by (int)function.
                Contract.Ensures((int)fn == rows.Count, "catalogue rows must follow ObjectFunction order");
                rows.Add(new ObjectEntry(fn, g, f, u, r));
            }

            Add(ObjectFunction.Hoe, Tool, H, CS, Farmer);
            Add(ObjectFunction.Sickle, Tool, H, CS, Farmer, Forager);
            Add(ObjectFunction.Shovel, Tool, H, CS, Farmer, Laborer, Miner);
            Add(ObjectFunction.Pitchfork, Tool, H, CS, Farmer);
            Add(ObjectFunction.Pickaxe, Tool, H, CSD, Miner);
            Add(ObjectFunction.Hammer, Tool, H, CS, Artisan, Laborer);
            Add(ObjectFunction.Saw, Tool, H, CS, Artisan);
            Add(ObjectFunction.Hatchet, Tool, H, CS, Forager, Laborer);
            Add(ObjectFunction.FishingRod, Tool, H, CS, Fisher);
            Add(ObjectFunction.FishingNet, Tool, Sf, CS, Fisher);
            Add(ObjectFunction.Chisel, Tool, H, CS, Artisan);
            Add(ObjectFunction.Wrench, Tool, H, CS, Artisan, Laborer);
            Add(ObjectFunction.Broom, Tool, H, CS, Laborer);
            Add(ObjectFunction.Spindle, Tool, H, CS, Artisan);
            Add(ObjectFunction.SewingKit, Tool, V, CS, Artisan);
            Add(ObjectFunction.Brush, Tool, H, CS, Performer, Scholar);
            Add(ObjectFunction.WalkingStaff, Tool, H, C, Leader, Scholar);

            Add(ObjectFunction.Loom, Mach, M, S, Artisan);
            Add(ObjectFunction.Forge, Mach, M, SD, Artisan);
            Add(ObjectFunction.Anvil, Mach, M, SD, Artisan);
            Add(ObjectFunction.Millstone, Mach, M, S, Farmer);
            Add(ObjectFunction.Press, Mach, M, S, Farmer, Merchant);
            Add(ObjectFunction.Kiln, Mach, M, S, Artisan);
            Add(ObjectFunction.WindPump, Mach, M, S, Farmer);
            Add(ObjectFunction.Crane, Mach, M, S, Laborer);
            Add(ObjectFunction.PrintingPress, Mach, M, S, Scholar);
            Add(ObjectFunction.Still, Mach, M, S, Healer, Merchant);
            Add(ObjectFunction.Generator, Mach, M, SD, Laborer);
            Add(ObjectFunction.SewingMachine, Mach, M, S, Artisan);
            Add(ObjectFunction.Automaton, Mach, Fig, SD, Performer, Scholar);
            Add(ObjectFunction.Drill, Mach, M, SD, Miner);

            Add(ObjectFunction.Cart, Veh, Vh, S, Merchant, Farmer);
            Add(ObjectFunction.Sled, Veh, Vh, S, Merchant);
            Add(ObjectFunction.Boat, Veh, Vh, S, Fisher);
            Add(ObjectFunction.Minecart, Veh, Vh, SD, Miner);
            Add(ObjectFunction.SteamCar, Veh, Vh, S, Merchant);
            Add(ObjectFunction.Airship, Veh, Vh, S, Merchant);
            Add(ObjectFunction.Wheelbarrow, Veh, Vh, S, Laborer, Farmer);
            Add(ObjectFunction.Palanquin, Veh, Vh, S, Leader);

            Add(ObjectFunction.Book, Rec, Doc, CSD, Scholar, Cleric);
            Add(ObjectFunction.Scroll, Rec, Doc, CSD, Scholar, Cleric);
            Add(ObjectFunction.Ledger, Rec, Doc, CS, Merchant);
            Add(ObjectFunction.Map, Rec, Doc, CSD, Merchant, Scholar);
            Add(ObjectFunction.Letter, Rec, Doc, CS, Merchant);
            Add(ObjectFunction.Newspaper, Rec, Doc, CS, Merchant);
            Add(ObjectFunction.Notice, Rec, Doc, SD, Leader);

            Add(ObjectFunction.Communicator, Dev, Dv, CSD, Guard, Merchant);
            Add(ObjectFunction.Terminal, Dev, Dv, SD, Scholar);
            Add(ObjectFunction.Camera, Dev, Dv, CS, Performer);
            Add(ObjectFunction.AudioPlayer, Dev, Dv, CS, Performer);
            Add(ObjectFunction.GameConsole, Dev, Dv, CSD, None);
            Add(ObjectFunction.Calculator, Dev, Dv, CS, Merchant);
            Add(ObjectFunction.Timepiece, Dev, Dv, CSD, Leader, Scholar);
            Add(ObjectFunction.Navigator, Dev, Dv, CSD, Merchant, Forager);
            Add(ObjectFunction.Spyglass, Dev, Dv, CS, Guard, Fisher);
            Add(ObjectFunction.Radio, Dev, Dv, S, Laborer);
            Add(ObjectFunction.Display, Dev, Dv, SD, Merchant);
            Add(ObjectFunction.Spectacles, Dev, Dv, C, Scholar);

            Add(ObjectFunction.Scale, Sci, Dv, CS, Merchant);
            Add(ObjectFunction.Microscope, Sci, Dv, SD, Scholar, Healer);
            Add(ObjectFunction.AlchemySet, Sci, V, CSD, Scholar, Healer);

            Add(ObjectFunction.Barrel, Cont, V, SD);
            Add(ObjectFunction.Crate, Cont, V, CSD, Laborer);
            Add(ObjectFunction.Sack, Cont, Sf, CSD, Farmer, Laborer);
            Add(ObjectFunction.Basket, Cont, V, CS, Forager, Farmer);
            Add(ObjectFunction.Jar, Cont, V, SD);
            Add(ObjectFunction.Bucket, Cont, V, CS, Farmer);
            Add(ObjectFunction.Backpack, Cont, Sf, C, Merchant, Forager);
            Add(ObjectFunction.Creel, Cont, V, CS, Fisher);
            Add(ObjectFunction.Quiver, Cont, V, CS, Forager, Guard);
            Add(ObjectFunction.Strongbox, Cont, V, CSD, Merchant);

            Add(ObjectFunction.Pot, Kit, V, SD);
            Add(ObjectFunction.Teaset, Kit, V, S);
            Add(ObjectFunction.Tableware, Kit, V, SD);
            Add(ObjectFunction.Mortar, Kit, V, CS, Healer);
            Add(ObjectFunction.Stove, Kit, M, S);

            Add(ObjectFunction.Torch, Lit, L, CSD, Guard);
            Add(ObjectFunction.Lantern, Lit, L, CSD, Guard, Fisher);
            Add(ObjectFunction.Candlestand, Lit, L, SD, Cleric);
            Add(ObjectFunction.Streetlamp, Lit, L, S);
            Add(ObjectFunction.Headlamp, Lit, L, C, Miner);

            Add(ObjectFunction.Table, Furn, F, SD);
            Add(ObjectFunction.Chair, Furn, F, SD);
            Add(ObjectFunction.Shelf, Furn, F, SD);
            Add(ObjectFunction.Stall, Furn, F, S, Merchant);
            Add(ObjectFunction.Workbench, Furn, F, SD, Artisan);
            Add(ObjectFunction.Signboard, Furn, F, S, Merchant);

            Add(ObjectFunction.Lute, Mus, Dv, CS, Performer);
            Add(ObjectFunction.Drum, Mus, Dv, CS, Performer);
            Add(ObjectFunction.Flute, Mus, H, CS, Performer);
            Add(ObjectFunction.Horn, Mus, H, CS, Guard);
            Add(ObjectFunction.Keyboard, Mus, Dv, S, Performer);
            Add(ObjectFunction.MusicBox, Mus, Dv, CSD, None);

            Add(ObjectFunction.Doll, Play, Fig, CS, None);
            Add(ObjectFunction.BoardGame, Play, Dv, CSD, None, Leader);
            Add(ObjectFunction.Ball, Play, Sf, CS, None);
            Add(ObjectFunction.Kite, Play, Sf, C, None);

            Add(ObjectFunction.MedKit, Med, V, CSD, Healer);

            Add(ObjectFunction.Censer, Rit, L, CSD, Cleric);
            Add(ObjectFunction.PrayerBeads, Rit, Sf, C, Cleric);
            Add(ObjectFunction.Altar, Rit, F, SD, Cleric);
            Add(ObjectFunction.Bell, Rit, V, CSD, Cleric);
            Add(ObjectFunction.Idol, Rit, Fig, SD, Cleric);
            Add(ObjectFunction.Banner, Rit, Sf, CSD, Leader, Guard);
            Add(ObjectFunction.Mask, Rit, Fig, CSD, Performer, Cleric);

            return rows.ToArray();
        }

        private static IReadOnlyList<ObjectFunction>[] BuildCarried()
        {
            var roles = (NpcRole[])Enum.GetValues(typeof(NpcRole));
            var result = new IReadOnlyList<ObjectFunction>[roles.Length];
            foreach (NpcRole role in roles)
            {
                var list = new List<ObjectFunction>();
                foreach (ObjectEntry e in Entries)
                {
                    if ((e.Uses & ObjectUse.Carried) != 0 && Contains(e.Roles, role)) list.Add(e.Function);
                }

                result[(int)role] = list.AsReadOnly();
            }

            return result;
        }

        // REQ: everyday-objects.md#擺設點 — a site stocks a scene object when one of its professions uses it or its
        // group belongs to the site; dungeons take every Dungeon-flagged row.
        private static IReadOnlyList<ObjectFunction>[] BuildSites()
        {
            var sites = (ObjectSite[])Enum.GetValues(typeof(ObjectSite));
            var result = new IReadOnlyList<ObjectFunction>[sites.Length];
            foreach (ObjectSite site in sites)
            {
                (NpcRole[] roles, ObjectGroup[] groups) = SiteRule(site);
                var list = new List<ObjectFunction>();
                foreach (ObjectEntry e in Entries)
                {
                    bool ok = site == ObjectSite.Dungeon
                        ? (e.Uses & ObjectUse.Dungeon) != 0
                        : (e.Uses & ObjectUse.Scene) != 0 && (Any(e.Roles, roles) || Array.IndexOf(groups, e.Group) >= 0);
                    if (ok) list.Add(e.Function);
                }

                result[(int)site] = list.AsReadOnly();
            }

            return result;
        }

        private static (NpcRole[] roles, ObjectGroup[] groups) SiteRule(ObjectSite site) => site switch
        {
            ObjectSite.Stall => (new[] { NpcRole.Merchant }, new[] { ObjectGroup.Container, ObjectGroup.Kitchen }),
            ObjectSite.Workshop => (new[] { NpcRole.Artisan }, new[] { ObjectGroup.Machine }),
            ObjectSite.Home => (new[] { NpcRole.None }, new[] { ObjectGroup.Furniture, ObjectGroup.Kitchen, ObjectGroup.Music }),
            ObjectSite.Street => (new[] { NpcRole.Leader, NpcRole.Laborer }, new[] { ObjectGroup.Light, ObjectGroup.Vehicle }),
            ObjectSite.Field => (new[] { NpcRole.Farmer, NpcRole.Forager }, Array.Empty<ObjectGroup>()),
            ObjectSite.Dock => (new[] { NpcRole.Fisher }, Array.Empty<ObjectGroup>()),
            ObjectSite.Mine => (new[] { NpcRole.Miner }, Array.Empty<ObjectGroup>()),
            ObjectSite.Shrine => (new[] { NpcRole.Cleric, NpcRole.Healer }, new[] { ObjectGroup.Ritual }),
            _ => (Array.Empty<NpcRole>(), Array.Empty<ObjectGroup>()),
        };

        private static bool Contains(IReadOnlyList<NpcRole> list, NpcRole role)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == role) return true;
            }

            return false;
        }

        private static bool Any(IReadOnlyList<NpcRole> list, NpcRole[] wanted)
        {
            foreach (NpcRole r in wanted)
            {
                if (Contains(list, r)) return true;
            }

            return false;
        }
    }
}
