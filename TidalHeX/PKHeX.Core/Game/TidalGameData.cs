using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PKHeX.Core;

/// <summary>Native data for the Ember Crest and Hidden Ocean HGSS save editor.</summary>
public static class TidalGameData
{
    public static bool Enabled { get; set; }
    public const ushort MaxSpecies = 1139;
    public const ushort MaxMove = 875;
    public const int MaxItem = 766;
    public const int FirstAlolaFormPersonal = 902;

    private static readonly ushort[] AlolaFormSpecies = [19, 20, 26, 27, 28, 37, 38, 50, 51, 52, 53, 74, 75, 76, 88, 89, 103, 105];

    public static int GetAlolaFormIndex(ushort species) => Array.IndexOf(AlolaFormSpecies, species);
    public const int MaxAbility = 255;

    public const ushort FirstKalosSpecies = 682;
    public const ushort LastKalosSpecies = 753;
    public const ushort KalosSpeciesOffset = 32;
    public const ushort FirstAlolaSpecies = 814;
    public const ushort LastAlolaSpecies = 901;
    public const ushort AlolaSpeciesOffset = 92;
    public const ushort FirstGalarSpecies = 920;

    private static readonly ushort[] GalarNational =
    [
        888, 889, 890, 891, 892, 892, 893, 894, 895, 896, 897, 898, 905, 144, 145, 146, 1001,
        1002, 1003, 1004, 1007, 1008, 1009, 1010, 1014, 1015, 1016, 1017, 1020, 1021, 1022, 1023, 1024, 1025,
        810, 811, 812, 813, 814, 815, 816, 817, 818, 819, 820, 821, 822, 823, 824, 825, 826, 827, 828, 829, 830, 831, 832, 833, 834, 835, 836, 837, 838, 839, 840, 841, 842, 843, 844, 845, 846, 847, 848, 849, 850, 851, 852, 853, 854, 855, 856, 857, 858, 859, 860, 861, 862, 863, 864, 865, 866, 867, 868, 869, 870, 871, 872, 873, 874, 875, 876, 877, 878, 879, 880, 881, 882, 883, 884, 885, 886, 887, 899, 900, 901, 902, 903, 904, 906, 907, 908, 909, 910, 911, 912, 913, 914, 915, 916, 917, 918, 919, 920, 921, 922, 923, 924, 925, 926, 927, 928, 929, 930, 931, 932, 933, 934, 935, 936, 937, 938, 939, 940, 941, 942, 943, 944, 945, 946, 947, 948, 949, 950, 951, 952, 953, 954, 955, 956, 957, 958, 959, 960, 961, 962, 963, 964, 965, 966, 967, 968, 969, 970, 971, 972, 973, 974, 975, 976, 977, 978, 979, 980, 981, 982, 983, 984, 985, 986, 987, 988, 989, 990, 991, 992, 993, 994, 995, 996, 997, 998, 999, 1000, 1005, 1006, 1011, 1012, 1013, 1018, 1019,
    ];

    public static ushort GetNationalSpecies(ushort species)
    {
        if (!Enabled || species < 650)
            return species;
        if (species is >= FirstKalosSpecies and <= LastKalosSpecies)
            return (ushort)(species - KalosSpeciesOffset);
        if (species is >= FirstAlolaSpecies and <= LastAlolaSpecies)
            return (ushort)(species - AlolaSpeciesOffset);
        if (species is >= FirstGalarSpecies and <= MaxSpecies)
            return GalarNational[species - FirstGalarSpecies];
        return 0;
    }

    public static bool IsSpecies(int id) => id is >= 0 and <= 649 or >= FirstKalosSpecies and <= LastKalosSpecies or >= FirstAlolaSpecies and <= LastAlolaSpecies or >= FirstGalarSpecies and <= MaxSpecies;
    public static bool IsHackSave(SaveFile sav) => Enabled && sav is SAV4HGSS;

    public static PersonalTable4 Personal => Data.Personal;
    public static ReadOnlySpan<ushort> HeldItems => Data.HeldItems;

    private static class Data
    {
        internal static readonly PersonalTable4 Personal = new(Util.GetBinaryResource("tidal_personal.bin"), MaxSpecies);
        internal static readonly byte[] PP = Util.GetBinaryResource("tidal_pp.bin");
        internal static readonly string[] Names = Util.GetStringList("tidal_gamenames");
        internal static readonly ushort[] HeldItems = Util.GetStringList("tidal_items")
            .Select(line => line.Split('\t', 2))
            .Where(parts => parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[1]))
            .Select(parts => ushort.Parse(parts[0], CultureInfo.InvariantCulture))
            .Where(id => id > 0 && id <= MaxItem)
            .ToArray();
    }

    public static int GetBasePP(ushort move) => move < Data.PP.Length ? Data.PP[move] : 0;

    public static string GetGameName(ushort species) => species < Data.Names.Length ? Data.Names[species] : string.Empty;

    public static string[] ExtendSpecies(string[] names)
    {
        int count = names.Length;
        if (!Enabled || count > MaxSpecies)
            return names;
        Array.Resize(ref names, MaxSpecies + 1);
        Array.Fill(names, string.Empty, count, names.Length - count);
        return names;
    }

    public static void ApplyNames(string[] names, string table, int first, int last)
    {
        if (!Enabled)
            return;
        foreach (string line in Util.GetStringList($"tidal_{table}"))
        {
            int tab = line.IndexOf('\t');
            if (tab < 1 || !int.TryParse(line.AsSpan(0, tab), NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                continue;
            if (id >= first && id <= last && id < names.Length)
                names[id] = line[(tab + 1)..];
        }
    }
}
