using System;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json.Nodes;
using PKHeX.Core;

public static partial class Api
{
    private const int Party = -1;
    private static SAV4? sav;
    private static byte[] footer = [];

    public static void Main()
    {
        TidalGameData.Enabled = true;
        GameInfo.CurrentLanguage = "en";
        GameInfo.Strings = GameInfo.GetStrings("en");
    }

    private static SAV4 Save => sav ?? throw new InvalidOperationException("No save is open.");
    private static GameStrings Text => GameInfo.Strings;

    [JSExport]
    public static string Load(byte[] data)
    {
        const int size = 0x80000;
        if (data.Length < size)
            return Fail("This is not a complete DS save file.");
        var raw = data[..size];
        if (!SAV4HGSS.HasTidalLayout(raw))
            return Fail("This is not an Ember Crest or Hidden Ocean save. Save in-game at least once, then try again.");
        if (SaveUtil.GetSaveFile(raw) is not SAV4HGSS s)
            return Fail("This save could not be read.");
        sav = s;
        footer = data[size..];
        return Trainer();
    }

    private static string Fail(string why) => new JsonObject { ["error"] = why }.ToJsonString();

    [JSExport]
    public static byte[] Export()
    {
        var bytes = Save.Write().ToArray();
        return [.. bytes, .. footer];
    }

    [JSExport]
    public static string Trainer() => new JsonObject
    {
        ["ot"] = Save.OT, ["tid"] = Save.TID16, ["sid"] = Save.SID16, ["female"] = Save.Gender == 1,
        ["money"] = Save.Money, ["maxMoney"] = Save.MaxMoney, ["hours"] = Save.PlayedHours, ["minutes"] = Save.PlayedMinutes, ["seconds"] = Save.PlayedSeconds,
        ["johto"] = Save.Badges, ["kanto"] = ((SAV4HGSS)Save).Badges16, ["version"] = Save.Version == GameVersion.SS ? "Hidden Ocean" : "Ember Crest",
        ["boxes"] = Save.BoxCount, ["box"] = Save.CurrentBox, ["valid"] = Save.ChecksumsValid,
    }.ToJsonString();

    [JSExport]
    public static string SetTrainer(string json)
    {
        var o = JsonNode.Parse(json)!.AsObject();
        if (o["ot"] is { } ot && (string)ot! is { Length: > 0 and <= 7 } name) Save.OT = name;
        if (o["money"] is { } m) Save.Money = (uint)Math.Clamp((long)m, 0, Save.MaxMoney);
        if (o["hours"] is { } h) Save.PlayedHours = Math.Clamp((int)h, 0, 999);
        return Trainer();
    }

    [JSExport]
    public static string Lists()
    {
        var src = GameInfo.FilteredSources = new FilteredGameDataSource(Save, GameInfo.Sources);
        return new JsonObject
        {
            ["species"] = Pairs(src.Species.Where(x => x.Value > 0)),
            ["moves"] = Pairs(src.Moves.Where(x => x.Value <= TidalGameData.MaxMove && x.Text.Length > 0)),
            ["items"] = Pairs(src.Items),
            ["balls"] = Pairs(src.Balls),
            ["natures"] = new JsonArray([.. Enumerable.Range(0, 25).Select(i => (JsonNode)Text.natures[i])]),
        }.ToJsonString();
    }

    private static JsonArray Pairs(System.Collections.Generic.IEnumerable<ComboItem> list)
        => new([.. list.OrderBy(x => x.Value != 0).ThenBy(x => x.Text, StringComparer.OrdinalIgnoreCase).Select(x => (JsonNode)new JsonArray(x.Value, x.Text))]);

    private static PK4 Read(int box, int slot) => (PK4)(box == Party ? Save.GetPartySlotAtIndex(slot) : Save.GetBoxSlotAtIndex(box, slot));

    private static void Write(PK4 pk, int box, int slot)
    {
        pk.RefreshChecksum();
        if (box != Party)
        {
            Save.SetBoxSlotAtIndex(pk, box, slot, EntityImportSettings.None);
            return;
        }
        pk.ResetPartyStats();
        Save.SetPartySlotAtIndex(pk, Math.Min(slot, Save.PartyCount), EntityImportSettings.None);
    }

    private static JsonNode? Brief(PK4 pk) => pk.Species == 0 ? null : new JsonObject
    {
        ["id"] = pk.Species, ["nat"] = TidalGameData.GetNationalSpecies(pk.Species), ["form"] = pk.Form,
        ["g"] = pk.Gender, ["egg"] = pk.IsEgg, ["shiny"] = pk.IsShiny, ["item"] = pk.HeldItem, ["lv"] = pk.CurrentLevel, ["name"] = pk.Nickname,
    };

    [JSExport]
    public static string Box(int box)
    {
        int count = box == Party ? 6 : 30;
        var arr = new JsonArray();
        for (int i = 0; i < count; i++)
            arr.Add(box == Party && i >= Save.PartyCount ? null : Brief(Read(box, i)));
        return new JsonObject { ["name"] = box == Party ? "Party" : ((IBoxDetailNameRead)Save).GetBoxName(box), ["mons"] = arr }.ToJsonString();
    }

    [JSExport]
    public static string Get(int box, int slot) => Detail(Read(box, slot)).ToJsonString();

    private static JsonObject Detail(PK4 pk)
    {
        var o = Brief(pk)!.AsObject();
        var pi = pk.PersonalInfo;
        Span<ushort> stats = stackalloc ushort[6];
        pk.LoadStats(pi, stats);
        o["species"] = Text.specieslist[pk.Species];
        o["nicked"] = pk.IsNicknamed;
        o["exp"] = pk.EXP;
        o["nature"] = (int)pk.Nature;
        o["ability"] = pk.Ability;
        o["abilityName"] = Text.abilitylist[pk.Ability];
        o["abilities"] = new JsonArray([.. new[] { pi.Ability1, pi.Ability2, pk.Ability }.Where(x => x != 0).Distinct().Select(x => (JsonNode)new JsonArray(x, Text.abilitylist[x]))]);
        o["itemName"] = Text.itemlist[pk.HeldItem];
        o["types"] = new JsonArray(pi.Type1, pi.Type2);
        o["genderless"] = pi.Genderless;
        o["dual"] = pi.IsDualGender;
        o["friend"] = pk.CurrentFriendship;
        o["iv"] = new JsonArray(pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE);
        o["ev"] = new JsonArray(pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE);
        o["stat"] = new JsonArray(stats[0], stats[1], stats[2], stats[4], stats[5], stats[3]);
        o["base"] = new JsonArray(pi.HP, pi.ATK, pi.DEF, pi.SPA, pi.SPD, pi.SPE);
        o["moves"] = new JsonArray([.. Enumerable.Range(0, 4).Select(i => (JsonNode)new JsonObject
        {
            ["id"] = pk.GetMove(i), ["name"] = Text.movelist[pk.GetMove(i)], ["pp"] = Pp(pk, i), ["ups"] = Ups(pk, i), ["max"] = pk.GetMovePP(pk.GetMove(i), Ups(pk, i)),
        })]);
        o["ot"] = pk.OriginalTrainerName; o["tid"] = pk.TID16; o["sid"] = pk.SID16; o["otf"] = pk.OriginalTrainerGender == 1;
        o["ball"] = pk.Ball; o["ballName"] = Text.balllist[pk.Ball];
        o["metLv"] = pk.MetLevel; o["met"] = GameInfo.GetLocationName(pk.IsEgg, pk.MetLocation, pk.Format, pk.Generation, pk.Version);
        o["date"] = pk.MetDate?.ToString("yyyy-MM-dd") ?? "";
        o["pokerus"] = pk.PokerusStrain != 0; o["cured"] = pk.IsPokerusCured;
        o["pid"] = pk.PID.ToString("X8");
        int forms = TidalGameData.GetAlolaFormIndex(pk.Species) >= 0 ? 2 : FormConverter.GetFormList(pk.Species, Text.types, Text.forms, GameInfo.GenderSymbolASCII, EntityContext.Gen4).Length;
        o["forms"] = Math.Max(1, forms);
        return o;
    }

    private static int Pp(PK4 pk, int i) => i switch { 0 => pk.Move1_PP, 1 => pk.Move2_PP, 2 => pk.Move3_PP, _ => pk.Move4_PP };
    private static int Ups(PK4 pk, int i) => i switch { 0 => pk.Move1_PPUps, 1 => pk.Move2_PPUps, 2 => pk.Move3_PPUps, _ => pk.Move4_PPUps };

    private static void SetMove(PK4 pk, int i, ushort move, int ups)
    {
        int pp = move == 0 ? 0 : pk.GetMovePP(move, ups);
        switch (i)
        {
            case 0: pk.Move1 = move; pk.Move1_PPUps = ups; pk.Move1_PP = pp; break;
            case 1: pk.Move2 = move; pk.Move2_PPUps = ups; pk.Move2_PP = pp; break;
            case 2: pk.Move3 = move; pk.Move3_PPUps = ups; pk.Move3_PP = pp; break;
            default: pk.Move4 = move; pk.Move4_PPUps = ups; pk.Move4_PP = pp; break;
        }
    }

    private static void Reroll(PK4 pk, int nature, int gender, int abilityBit, bool shiny)
    {
        byte ratio = pk.PersonalInfo.Gender;
        var rnd = Random.Shared;
        for (int i = 0; i < 5_000_000; i++)
        {
            uint lo = (uint)rnd.Next(0x10000);
            uint hi = shiny ? lo ^ pk.TID16 ^ (uint)pk.SID16 ^ (uint)rnd.Next(8) : (uint)rnd.Next(0x10000);
            uint pid = (hi << 16) | lo;
            if (pid % 25 != nature || (abilityBit >= 0 && (pid & 1) != abilityBit))
                continue;
            if (EntityGender.GetFromPIDAndRatio(pid, ratio) != gender)
                continue;
            if (((lo ^ hi ^ pk.TID16 ^ pk.SID16) < 8) != shiny)
                continue;
            pk.PID = pid;
            pk.Gender = (byte)gender;
            return;
        }
        throw new InvalidOperationException("That combination is not possible.");
    }

    private static int AbilityBit(PK4 pk)
    {
        var pi = pk.PersonalInfo;
        return pi.Ability2 == 0 || pi.Ability1 == pi.Ability2 ? -1 : pk.Ability == pi.Ability2 ? 1 : pk.Ability == pi.Ability1 ? 0 : -1;
    }

    private static void Species(PK4 pk, ushort species)
    {
        byte level = pk.CurrentLevel;
        bool nicked = pk.IsNicknamed;
        bool shiny = pk.Species != 0 && pk.IsShiny;
        int nature = (int)pk.Nature;
        pk.Species = species;
        pk.Form = 0;
        pk.CurrentLevel = level;
        var pi = pk.PersonalInfo;
        pk.Ability = pi.Ability1;
        int gender = pi.Genderless ? 2 : pi.OnlyFemale ? 1 : pi.OnlyMale ? 0 : pk.Gender == 1 ? 1 : 0;
        Reroll(pk, nature, gender, AbilityBit(pk), shiny);
        if (!nicked)
            DefaultName(pk);
    }

    private static void DefaultName(PK4 pk)
    {
        pk.Nickname = SpeciesName.GetSpeciesNameGeneration(pk.Species, pk.Language, 4);
        pk.IsNicknamed = false;
    }

    [JSExport]
    public static string Set(int box, int slot, string json)
    {
        try
        {
            var pk = Read(box, slot);
            var o = JsonNode.Parse(json)!.AsObject();
            foreach (var (key, v) in o)
                Apply(pk, key, v!);
            Write(pk, box, slot);
            return Get(box, slot);
        }
        catch (InvalidOperationException e) { return Fail(e.Message); }
    }

    private static void Apply(PK4 pk, string key, JsonNode v)
    {
        switch (key)
        {
            case "species": Species(pk, (ushort)(int)v); break;
            case "form": pk.Form = (byte)(int)v; pk.Ability = pk.PersonalInfo.Ability1; break;
            case "level": pk.CurrentLevel = (byte)Math.Clamp((int)v, 1, 100); break;
            case "nature": Reroll(pk, (int)v, pk.Gender, AbilityBit(pk), pk.IsShiny); break;
            case "gender": Reroll(pk, (int)pk.Nature, (int)v, AbilityBit(pk), pk.IsShiny); break;
            case "shiny": Reroll(pk, (int)pk.Nature, pk.Gender, AbilityBit(pk), (bool)v); break;
            case "ability": pk.Ability = (int)v; Reroll(pk, (int)pk.Nature, pk.Gender, AbilityBit(pk), pk.IsShiny); break;
            case "item": pk.HeldItem = (int)v; break;
            case "friend": pk.CurrentFriendship = (byte)Math.Clamp((int)v, 0, 255); break;
            case "ball": pk.Ball = (byte)(int)v; break;
            case "metLv": pk.MetLevel = (byte)Math.Clamp((int)v, 0, 100); break;
            case "date": if (DateOnly.TryParse((string)v!, out var d)) pk.MetDate = d; break;
            case "pokerus": pk.PokerusStrain = (bool)v ? 1 : 0; pk.PokerusDays = (bool)v ? 1 : 0; break;
            case "iv":
                var iv = v.AsArray().Select(x => Math.Clamp((int)x!, 0, 31)).ToArray();
                (pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE) = (iv[0], iv[1], iv[2], iv[3], iv[4], iv[5]);
                break;
            case "ev":
                var ev = v.AsArray().Select(x => Math.Clamp((int)x!, 0, 252)).ToArray();
                if (ev.Sum() > 510)
                    throw new InvalidOperationException("EVs can add up to 510 at most.");
                (pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE) = (ev[0], ev[1], ev[2], ev[3], ev[4], ev[5]);
                break;
            case "move":
                int i = (int)v["slot"]!;
                SetMove(pk, i, (ushort)(int)v["id"]!, Math.Clamp((int)v["ups"]!, 0, 3));
                pk.FixMoves();
                break;
            case "ot": Named((string)v!, 7, s => pk.OriginalTrainerName = s, () => pk.OriginalTrainerName); break;
            case "tid": case "sid":
                bool shiny = pk.IsShiny;
                if (key == "tid") pk.TID16 = (ushort)Math.Clamp((int)v, 0, 65535); else pk.SID16 = (ushort)Math.Clamp((int)v, 0, 65535);
                if (pk.IsShiny != shiny) Reroll(pk, (int)pk.Nature, pk.Gender, AbilityBit(pk), shiny);
                break;
            case "nickname":
                if (string.IsNullOrWhiteSpace((string)v!)) { DefaultName(pk); break; }
                Named((string)v!, 10, s => pk.Nickname = s, () => pk.Nickname);
                pk.IsNicknamed = pk.Nickname != SpeciesName.GetSpeciesNameGeneration(pk.Species, pk.Language, 4);
                break;
            default: throw new InvalidOperationException("Unknown field " + key);
        }
    }

    private static void Named(string s, int max, Action<string> set, Func<string> get)
    {
        if (s.Length == 0 || s.Length > max)
            throw new InvalidOperationException($"Names here can be 1 to {max} letters.");
        set(s);
        if (get() != s)
            throw new InvalidOperationException("The game's font does not have one of those characters.");
    }

    [JSExport]
    public static string New(int box, int slot, int species)
    {
        var pk = new PK4
        {
            Language = Save.Language == 0 ? (int)LanguageID.English : Save.Language, Version = Save.Version,
            OriginalTrainerName = Save.OT, TID16 = Save.TID16, SID16 = Save.SID16, OriginalTrainerGender = Save.Gender,
            Ball = 4, MetDate = DateOnly.FromDateTime(DateTime.Now), MetLocation = 126, MetLevel = 5, Nature = 0,
        };
        pk.Species = (ushort)species;
        pk.CurrentLevel = 5;
        Species(pk, (ushort)species);
        Reroll(pk, Random.Shared.Next(25), pk.Gender, AbilityBit(pk), false);
        pk.SetRandomIVs();
        pk.CurrentFriendship = pk.PersonalInfo.BaseFriendship;
        SetMove(pk, 0, 33, 0);
        Write(pk, box, slot);
        return Get(box, box == Party ? Save.PartyCount - 1 : slot);
    }

    [JSExport]
    public static string Delete(int box, int slot)
    {
        if (box == Party)
        {
            if (Save.PartyCount <= 1)
                return Fail("You need at least one Pokémon in your party.");
            Save.DeletePartySlot(slot);
        }
        else
        {
            Save.SetBoxSlotAtIndex(Save.BlankPKM, box, slot, EntityImportSettings.None);
        }
        return "{}";
    }

    [JSExport]
    public static string Move(int fromBox, int fromSlot, int toBox, int toSlot)
    {
        var a = Read(fromBox, fromSlot);
        bool empty = toBox == Party ? toSlot >= Save.PartyCount : Read(toBox, toSlot).Species == 0;
        if (fromBox == Party && Save.PartyCount <= 1 && empty)
            return Fail("You need at least one Pokémon in your party.");
        if (empty)
        {
            if (fromBox == Party && toBox == Party)
                toSlot = Save.PartyCount;
            Write(a, toBox, toSlot);
            return Delete(fromBox, fromSlot);
        }
        var b = Read(toBox, toSlot);
        Write(a, toBox, toSlot);
        Write(b, fromBox, fromSlot);
        return "{}";
    }

    [JSExport]
    public static string Clone(int box, int slot)
    {
        var pk = Read(box, slot);
        int first = Math.Max(box, 0);
        for (int n = 0; n < Save.BoxCount; n++)
        {
            int b = (first + n) % Save.BoxCount;
            for (int s = 0; s < 30; s++)
            {
                if (Read(b, s).Species != 0)
                    continue;
                Write(pk, b, s);
                return new JsonObject { ["box"] = b, ["slot"] = s }.ToJsonString();
            }
        }
        return Fail("Your boxes are full.");
    }
}
