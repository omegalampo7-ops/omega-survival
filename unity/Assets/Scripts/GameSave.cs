
// Whole file is behind a define: add OMEGA_NO_SAVE to the scripting define symbols to drop it
// from a build without touching any other file.
#if !OMEGA_NO_SAVE
using System.IO;
using UnityEngine;

// OMEGA SURVIVAL - GameSave
// Saves the whole run and loads it back: the world tiles, the walls behind them, where the
// player is, what the player carries, and how far the quest got.
//
// No packages, no JSON library, no PlayerPrefs size limit: the world is run-length encoded
// into one small file under Application.persistentDataPath, which works on Android and on
// WebGL (IndexedDB) the same way.
public static class GameSave
{
    const string FileName = "omega-survival.sav";
    const int Version = 1;

    public static string Path
    {
        get { return System.IO.Path.Combine(Application.persistentDataPath, FileName); }
    }

    public static bool Exists()
    {
        try { return File.Exists(Path); }
        catch { return false; }
    }

    public static void Delete()
    {
        try { if (File.Exists(Path)) File.Delete(Path); }
        catch { }
    }

    // ------------------------------------------------------------------
    public static bool Save(byte[] tiles, byte[] walls, int worldW, int worldH,
                            int cx, int cy, float px, float py,
                            int stage, int depth, Inventory inv)
    {
        if (tiles == null || walls == null || inv == null) return false;
        if (tiles.Length < worldW * worldH) return false;

        try
        {
            using (var ms = new MemoryStream(tiles.Length / 2 + 512))
            {
                using (var w = new BinaryWriter(ms))
                {
                    w.Write(Version);
                    w.Write(worldW);
                    w.Write(worldH);
                    w.Write(cx);
                    w.Write(cy);
                    w.Write(px);
                    w.Write(py);
                    w.Write(stage);
                    w.Write(depth);
                    w.Write(inv.Get(Inventory.Item.Wood));
                    w.Write(inv.Get(Inventory.Item.Stone));
                    w.Write(inv.Get(Inventory.Item.Dirt));
                    w.Write(inv.Get(Inventory.Item.Pickaxe));
                    WriteRle(w, tiles, worldW * worldH);
                    WriteRle(w, walls, worldW * worldH);
                }
                File.WriteAllBytes(Path, ms.ToArray());
            }
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("GameSave.Save failed: " + e.Message);
            return false;
        }
    }

    // ------------------------------------------------------------------
    public static bool Load(byte[] tiles, byte[] walls, int worldW, int worldH,
                            out int cx, out int cy, out float px, out float py,
                            out int stage, out int depth, Inventory inv)
    {
        cx = 0; cy = 0; px = 0f; py = 0f; stage = 0; depth = 0;
        if (tiles == null || walls == null || inv == null) return false;
        if (!Exists()) return false;

        try
        {
            byte[] all = File.ReadAllBytes(Path);
            using (var ms = new MemoryStream(all))
            using (var r = new BinaryReader(ms))
            {
                if (r.ReadInt32() != Version) return false;
                int ww = r.ReadInt32();
                int wh = r.ReadInt32();
                if (ww != worldW || wh != worldH) return false;   // a different world: do not paste it

                cx = r.ReadInt32();
                cy = r.ReadInt32();
                px = r.ReadSingle();
                py = r.ReadSingle();
                stage = r.ReadInt32();
                depth = r.ReadInt32();
                inv.Set(Inventory.Item.Wood, r.ReadInt32());
                inv.Set(Inventory.Item.Stone, r.ReadInt32());
                inv.Set(Inventory.Item.Dirt, r.ReadInt32());
                inv.Set(Inventory.Item.Pickaxe, r.ReadInt32());

                if (!ReadRle(r, tiles, worldW * worldH)) return false;
                if (!ReadRle(r, walls, worldW * worldH)) return false;
            }
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("GameSave.Load failed: " + e.Message);
            return false;
        }
    }

    // ------------------------------------------------------------------
    // run-length encoding: [byte value][ushort run length], runs longer than 65535 are split
    static void WriteRle(BinaryWriter w, byte[] data, int n)
    {
        int i = 0;
        while (i < n)
        {
            byte v = data[i];
            int run = 1;
            while (i + run < n && data[i + run] == v && run < 65535) run++;
            w.Write(v);
            w.Write((ushort)run);
            i += run;
        }
    }

    static bool ReadRle(BinaryReader r, byte[] data, int n)
    {
        int i = 0;
        while (i < n)
        {
            if (r.BaseStream.Position >= r.BaseStream.Length) return false;
            byte v = r.ReadByte();
            int run = r.ReadUInt16();
            if (run <= 0) return false;
            for (int k = 0; k < run && i < n; k++) data[i++] = v;
        }
        return true;
    }
}
#endif
