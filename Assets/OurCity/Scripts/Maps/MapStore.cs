using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace OurCity.Maps
{
    public static class CityImporter
    {
        public static void CheckFile(string path, string extension, string layer)
        {
            if (!File.Exists(path)) throw new FileNotFoundException($"Select an existing {layer} file.");
            if (!string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Use a {extension} file for {layer}.");
        }

        public static CityModel Generate(MapRecord map, string csv, string asc)
        {
            map.Validate();
            CheckFile(csv, ".csv", "building");
            CheckFile(asc, ".asc", "elevation");
            var grid = ElevationGrid.Read(asc);
            grid.RequireCoverage(map);
            var model = new CityModel();
            grid.Mesh(map, model.terrain);
            map.buildings = map.unknownHeights = 0;
            Footprints.Read(csv, map, grid, model);
            return model;
        }
    }

    public sealed class MapStore
    {
        readonly string root;
        const string Manifest = "manifest.json", Geometry = "geometry.bin", Flight = "flight.json";
        const int LegacySignature = 0x314D434F, Signature = 0x324D434F; // OCM1, OCM2

        public MapStore(string root) { this.root = Path.GetFullPath(root); }

        string Folder(string id)
        {
            if (!Guid.TryParseExact(id,"N",out _)) throw new InvalidDataException("Invalid map ID.");
            string path = Path.Combine(root,id);
            if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("The map directory is a link.");
            return path;
        }
        MapRecord Read(string id)
        {
            var map = JsonUtility.FromJson<MapRecord>(File.ReadAllText(Path.Combine(Folder(id),Manifest)));
            if (map == null || map.id != id || map.version != 1 || map.crs != "EPSG:5179")
                throw new InvalidDataException("Invalid or unsupported city map manifest.");
            map.Validate();
            return map;
        }

        public List<MapRecord> List(List<string> errors)
        {
            var maps = new List<MapRecord>();
            if (!Directory.Exists(root)) return maps;
            foreach (var dir in Directory.GetDirectories(root))
            {
                string id = Path.GetFileName(dir);
                if (!Guid.TryParseExact(id,"N",out _)) continue;
                try { maps.Add(Read(id)); }
                catch (Exception ex) { errors.Add($"Could not read map {id}: {ex.Message}"); }
            }
            maps.Sort((a,b) => string.Compare(a.name,b.name,StringComparison.CurrentCulture));
            return maps;
        }

        static void WriteJson(string path, object record, MapAttempt attempt = null)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(record,true));
            using var file = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            file.Write(bytes,0,bytes.Length);
            attempt?.Stage("manifest_flush", "Flushing map metadata…");
            file.Flush(true);
        }

        static void WriteSurface(BinaryWriter writer, MapSurface s)
        {
            writer.Write(s.vertices.Count);
            writer.Write(s.triangles.Count);
            foreach (var p in s.vertices) { writer.Write(p.x); writer.Write(p.y); writer.Write(p.z); }
            foreach (int i in s.triangles) writer.Write(i);
        }

        static void ReadSurface(BinaryReader reader, MapSurface s)
        {
            int points = reader.ReadInt32(), indices = reader.ReadInt32();
            if (points < 0 || indices < 0 || indices % 3 != 0 ||
                12L*points+4L*indices > reader.BaseStream.Length-reader.BaseStream.Position)
                throw new InvalidDataException("Incomplete city mesh.");
            s.vertices.Capacity = points;
            s.triangles.Capacity = indices;
            for (int i = 0; i < points; i++)
            {
                var p = new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                if (float.IsInfinity(p.sqrMagnitude) || float.IsNaN(p.sqrMagnitude))
                    throw new InvalidDataException("Invalid city mesh coordinates.");
                s.vertices.Add(p);
            }
            for (int i = 0; i < indices; i++)
            {
                int index = reader.ReadInt32();
                if ((uint)index >= points) throw new InvalidDataException("Invalid city mesh index.");
                s.triangles.Add(index);
            }
        }

        public MapRecord Create(MapRecord draft, string csv, string asc, out CityModel model)
        {
            var record = JsonUtility.FromJson<MapRecord>(JsonUtility.ToJson(draft));
            model = CityImporter.Generate(record,csv,asc);
            return SaveSnapshot(record, model);
        }

        internal MapRecord SaveSnapshot(MapRecord record, CityModel model, MapAttempt attempt = null)
        {
            attempt?.Stage("save_prepare", "Preparing map files…");
            record.Validate();
            record.id = Guid.NewGuid().ToString("N");
            record.footprints.imported = record.elevation.imported = DateTimeOffset.Now.ToString("o");
            Directory.CreateDirectory(root);
            string stage = Path.Combine(root,".creating-"+record.id);
            Directory.CreateDirectory(stage);
            try
            {
                attempt?.Stage("geometry_write", "Writing terrain and buildings…");
                using (var file = new FileStream(Path.Combine(stage,Geometry),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using (var writer = new BinaryWriter(file))
                {
                    writer.Write(Signature);
                    WriteSurface(writer,model.terrain);
                    WriteSurface(writer,model.buildings);
                    RoofFootprint.Write(writer, model.clearance);
                    attempt?.Stage("geometry_flush", "Flushing map geometry…");
                    writer.Flush();
                    file.Flush(true);
                }
                attempt?.Stage("manifest_write", "Writing map metadata…");
                WriteJson(Path.Combine(stage,Manifest),record,attempt);
                attempt?.Stage("finalize", "Finalizing saved map…");
                Directory.Move(stage,Folder(record.id));
                return record;
            }
            catch { attempt?.NoteFailure(); throw; }
            finally
            {
                attempt?.Stage("cleanup", "Checking staged files…");
                if (Directory.Exists(stage)) RemoveFiles(stage);
            }
        }

        public MapRecord Open(string id, out CityModel model)
        {
            var record = Read(id);
            model = new CityModel();
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(Folder(id),Geometry)));
            int signature = reader.ReadInt32();
            if (signature != Signature && signature != LegacySignature)
                throw new InvalidDataException("Unsupported city mesh.");
            ReadSurface(reader,model.terrain);
            record.MeasureTerrain(model.terrain);
            ReadSurface(reader,model.buildings);
            if (signature == Signature) RoofFootprint.Read(reader, model.clearance);
            else model.legacyClearance = true;
            if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("Unexpected mesh data.");
            return record;
        }

        public MapRecord Rename(string id, string name)
        {
            var record = Read(id);
            record.name = MapRecord.CheckName(name);
            ReplaceJson(Path.Combine(Folder(id),Manifest), record);
            return record;
        }

        internal MapFlightData ReadFlight(string id)
        {
            string path = Path.Combine(Folder(id), Flight);
            try
            {
                return MapFlightData.Read(File.ReadAllText(path));
            }
            catch (FileNotFoundException) { return new MapFlightData(); }
        }

        internal void SaveFlight(string id, MapFlightData data)
        {
            Read(id);
            ReplaceJson(Path.Combine(Folder(id), Flight), data);
        }

        static void ReplaceJson(string path, object record)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                WriteJson(temp, record);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { File.Delete(temp); }
        }

        static void RemoveFiles(string folder)
        {
            File.Delete(Path.Combine(folder,Manifest));
            File.Delete(Path.Combine(folder,Geometry));
            File.Delete(Path.Combine(folder,Flight));
            foreach (var temp in Directory.EnumerateFiles(folder, "flight.json.*.tmp"))
                File.Delete(temp);
            foreach (var temp in Directory.EnumerateFiles(folder, "manifest.json.*.tmp"))
                File.Delete(temp);
            Directory.Delete(folder);
        }

        public void Delete(string id)
        {
            Read(id);
            string path = Folder(id);
            string hidden = Path.Combine(root,".deleting-"+id);
            Directory.Move(path,hidden);
            RemoveFiles(hidden);
        }
    }
}
