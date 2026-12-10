using System;
using System.IO;

namespace CDKansiStudio
{
    // Käyttöliittymän kieli: oletuksena englanti, valinta tallennetaan (sivu kertoo valinnan setLang-komennolla)
    static class L
    {
        static string FilePath => Path.Combine(Program.DataDir, "kieli.txt");
        public static string Lang = "en";
        public static void Load() { try { var v = File.ReadAllText(FilePath).Trim(); if (v == "fi" || v == "en") Lang = v; } catch { } }
        public static void Save(string v) { if (v != "fi" && v != "en") return; Lang = v; try { File.WriteAllText(FilePath, v); } catch { } }
        public static bool Fi => Lang == "fi";
        public static string T(string fi, string en) => Fi ? fi : en;
    }
}
