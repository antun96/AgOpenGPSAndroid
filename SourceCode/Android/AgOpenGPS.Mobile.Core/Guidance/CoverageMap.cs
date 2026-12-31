using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AgOpenGPS.Mobile.Core.Guidance
{
    /// <summary>A tile of the coverage map, for drawing.</summary>
    public readonly struct CoverageTileInfo
    {
        public CoverageTileInfo(int tx, int ty, int version)
        {
            TileX = tx;
            TileY = ty;
            Version = version;
        }

        public int TileX { get; }
        public int TileY { get; }
        /// <summary>Changes whenever a cell of the tile changes: redraw cached bitmaps then.</summary>
        public int Version { get; }
    }

    /// <summary>
    /// Worked ground as a grid of <see cref="CellSize"/> cells on its own local plane, stored in
    /// tiles of 64 x 64 cells (16 x 16 m) that exist only where something was worked. Each cell
    /// counts how often it was covered, so the worked area counts ground once and overlap is known.
    /// Thread safe.
    /// </summary>
    public sealed class CoverageMap
    {
        public const double CellSize = 0.25;
        public const int TileCells = 64;
        public const double TileMeters = TileCells * CellSize;
        private const string Magic = "AOGCOV3";   // + the worked strips as shapes
        private const string MagicV2 = "AOGCOV2"; // + sowing quality
        private const string MagicV1 = "AOGCOV1";

        /// <summary>How well a row was sown on a cell (planter monitor): none, OK, warning, alarm.</summary>
        public const byte QualityNone = 0, QualityOk = 1, QualityWarn = 2, QualityAlarm = 3;

        private readonly object _lock = new object();
        private readonly Dictionary<long, Tile> _tiles = new Dictionary<long, Tile>();
        private List<GeoPoint> _boundary; // on this map's plane
        private List<List<GeoPoint>> _holes = new List<List<GeoPoint>>(); // obstacles, on this map's plane
        private long _covered, _overlap, _coveredInside;
        private long _warnCells, _alarmCells;
        private CoverageSwaths _swaths = new CoverageSwaths();
        private bool _swathsComplete = true; // false for maps from older files: their strips were never recorded

        public CoverageMap(double originLatitude, double originLongitude)
        {
            Plane = new LocalPlane(originLatitude, originLongitude);
        }

        public LocalPlane Plane { get; }

        /// <summary>True when something changed since the last <see cref="Save"/>.</summary>
        public bool Dirty { get; private set; }

        public double CoveredSquareMeters { get { lock (_lock) return _covered * CellSize * CellSize; } }
        public double OverlapSquareMeters { get { lock (_lock) return _overlap * CellSize * CellSize; } }
        /// <summary>Ground where a planter row warned (yellow), m².</summary>
        public double WarnSquareMeters { get { lock (_lock) return _warnCells * CellSize * CellSize; } }
        /// <summary>Ground where a planter row was in alarm (red: not sown properly), m².</summary>
        public double AlarmSquareMeters { get { lock (_lock) return _alarmCells * CellSize * CellSize; } }
        /// <summary>Worked area inside the boundary; NaN without a boundary.</summary>
        public double CoveredInsideSquareMeters
        {
            get { lock (_lock) return _boundary == null ? double.NaN : _coveredInside * CellSize * CellSize; }
        }

        /// <summary>
        /// Sets the field boundary (latitude/longitude points) and its obstacles for the "inside"
        /// count (ground inside an obstacle does not count), or clears it.
        /// </summary>
        public void SetBoundary(IReadOnlyList<TrackPoint> boundary, IReadOnlyList<List<TrackPoint>> holes = null)
        {
            lock (_lock)
            {
                if (boundary == null || boundary.Count < 3)
                {
                    _boundary = null;
                    _coveredInside = 0;
                    return;
                }
                _boundary = new List<GeoPoint>(boundary.Count);
                foreach (TrackPoint p in boundary) _boundary.Add(Plane.ToLocal(p.Latitude, p.Longitude));
                _holes = new List<List<GeoPoint>>();
                if (holes != null)
                    foreach (List<TrackPoint> h in holes)
                        if (h != null && h.Count >= 3) _holes.Add(h.Select(p => Plane.ToLocal(p.Latitude, p.Longitude)).ToList());

                _coveredInside = 0;
                foreach (KeyValuePair<long, Tile> kv in _tiles)
                {
                    Unpack(kv.Key, out int tx, out int ty);
                    byte[] c = kv.Value.Counts;
                    for (int i = 0; i < c.Length; i++)
                        if (c[i] > 0 && InsideBoundary(tx * TileCells + (i % TileCells), ty * TileCells + (i / TileCells))) _coveredInside++;
                }
            }
        }

        /// <summary>
        /// Marks the cells whose centre lies in the quadrilateral a-b-c-d (corners in order, on this
        /// map's plane) as covered once more.
        /// </summary>
        public void PaintQuad(GeoPoint a, GeoPoint b, GeoPoint c, GeoPoint d)
        {
            var quad = new[] { a, b, c, d };
            double minN = Math.Min(Math.Min(a.Northing, b.Northing), Math.Min(c.Northing, d.Northing));
            double maxN = Math.Max(Math.Max(a.Northing, b.Northing), Math.Max(c.Northing, d.Northing));
            double minE = Math.Min(Math.Min(a.Easting, b.Easting), Math.Min(c.Easting, d.Easting));
            double maxE = Math.Max(Math.Max(a.Easting, b.Easting), Math.Max(c.Easting, d.Easting));
            if (maxN - minN > 200 || maxE - minE > 200) return; // a jump, not a strip

            int x0 = (int)Math.Floor(minE / CellSize), x1 = (int)Math.Floor(maxE / CellSize);
            int y0 = (int)Math.Floor(minN / CellSize), y1 = (int)Math.Floor(maxN / CellSize);

            lock (_lock)
            {
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var centre = new GeoPoint((y + 0.5) * CellSize, (x + 0.5) * CellSize);
                        if (Geometry.Contains(quad, centre)) Increment(x, y);
                    }
                }
            }
        }

        /// <summary>
        /// Marks how well the cells whose centre lies in a-b-c-d were sown (one planter row's strip):
        /// <see cref="QualityOk"/>, <see cref="QualityWarn"/> or <see cref="QualityAlarm"/>. The latest
        /// pass over a cell decides its colour.
        /// </summary>
        public void PaintQuality(GeoPoint a, GeoPoint b, GeoPoint c, GeoPoint d, byte quality)
        {
            if (quality == QualityNone || quality > QualityAlarm) return;
            var quad = new[] { a, b, c, d };
            double minN = Math.Min(Math.Min(a.Northing, b.Northing), Math.Min(c.Northing, d.Northing));
            double maxN = Math.Max(Math.Max(a.Northing, b.Northing), Math.Max(c.Northing, d.Northing));
            double minE = Math.Min(Math.Min(a.Easting, b.Easting), Math.Min(c.Easting, d.Easting));
            double maxE = Math.Max(Math.Max(a.Easting, b.Easting), Math.Max(c.Easting, d.Easting));
            if (maxN - minN > 200 || maxE - minE > 200) return;
            int x0 = (int)Math.Floor(minE / CellSize), x1 = (int)Math.Floor(maxE / CellSize);
            int y0 = (int)Math.Floor(minN / CellSize), y1 = (int)Math.Floor(maxN / CellSize);
            lock (_lock)
            {
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var centre = new GeoPoint((y + 0.5) * CellSize, (x + 0.5) * CellSize);
                        if (Geometry.Contains(quad, centre)) SetQuality(x, y, quality);
                    }
            }
        }

        private void SetQuality(int x, int y, byte q)
        {
            int tx = FloorDiv(x, TileCells), ty = FloorDiv(y, TileCells);
            long key = Pack(tx, ty);
            if (!_tiles.TryGetValue(key, out Tile tile))
            {
                tile = new Tile();
                _tiles[key] = tile;
            }
            tile.Quality ??= new byte[TileCells * TileCells];
            int i = (y - ty * TileCells) * TileCells + (x - tx * TileCells);
            byte before = tile.Quality[i];
            if (before == q) return;
            tile.Quality[i] = q;
            tile.Version++;
            Dirty = true;
            if (before == QualityWarn) _warnCells--;
            else if (before == QualityAlarm) _alarmCells--;
            if (q == QualityWarn) _warnCells++;
            else if (q == QualityAlarm) _alarmCells++;
        }

        /// <summary>A copy of a tile's sowing quality (row 0 = south), or null when nothing was sown with a planter monitor there.</summary>
        public byte[] CopyQuality(int tx, int ty)
        {
            lock (_lock)
            {
                return _tiles.TryGetValue(Pack(tx, ty), out Tile t) && t.Quality != null ? (byte[])t.Quality.Clone() : null;
            }
        }

        /// <summary>Records the strip just worked as a shape too (for smooth drawing), with the planter rows' colours or null.</summary>
        public void AddSwath(GeoPoint prevLeft, GeoPoint prevRight, GeoPoint left, GeoPoint right, byte[] rows)
        {
            lock (_lock)
            {
                _swaths.Add(prevLeft, prevRight, left, right, rows);
                Dirty = true;
            }
        }

        /// <summary>True when every worked strip is also kept as a shape (not for maps from older files).</summary>
        public bool HasSwaths { get { lock (_lock) return _swathsComplete && _swaths.RunCount > 0; } }

        /// <summary>Points kept for the shapes (for checking how big they get).</summary>
        public int SwathPointCount { get { lock (_lock) return _swaths.PointCount; } }

        /// <summary>The worked strips in an area of this map's plane, as quads; and the rows that warned or alarmed, with their colour.</summary>
        public void SwathsInView(double minN, double maxN, double minE, double maxE, List<GeoPoint[]> worked, List<(GeoPoint[] Quad, byte Quality)> rows)
        {
            lock (_lock) _swaths.InView(minN, maxN, minE, maxE, worked, rows);
        }

        private void Increment(int x, int y)
        {
            int tx = FloorDiv(x, TileCells), ty = FloorDiv(y, TileCells);
            long key = Pack(tx, ty);
            if (!_tiles.TryGetValue(key, out Tile tile))
            {
                tile = new Tile();
                _tiles[key] = tile;
            }
            int i = (y - ty * TileCells) * TileCells + (x - tx * TileCells);
            byte before = tile.Counts[i];
            if (before == byte.MaxValue) return;
            tile.Counts[i] = (byte)(before + 1);
            tile.Version++;
            Dirty = true;
            if (before == 0)
            {
                _covered++;
                if (_boundary != null && InsideBoundary(x, y)) _coveredInside++;
            }
            else if (before == 1)
            {
                _overlap++;
            }
        }

        private bool InsideBoundary(int x, int y)
        {
            var p = new GeoPoint((y + 0.5) * CellSize, (x + 0.5) * CellSize);
            if (!Geometry.Contains(_boundary, p)) return false;
            foreach (List<GeoPoint> h in _holes) if (Geometry.Contains(h, p)) return false;
            return true;
        }

        /// <summary>Tiles overlapping the given area of this map's plane.</summary>
        public List<CoverageTileInfo> TilesIn(double minN, double maxN, double minE, double maxE)
        {
            int tx0 = (int)Math.Floor(minE / TileMeters), tx1 = (int)Math.Floor(maxE / TileMeters);
            int ty0 = (int)Math.Floor(minN / TileMeters), ty1 = (int)Math.Floor(maxN / TileMeters);
            var list = new List<CoverageTileInfo>();
            lock (_lock)
            {
                if ((long)(tx1 - tx0 + 1) * (ty1 - ty0 + 1) > _tiles.Count)
                {
                    foreach (KeyValuePair<long, Tile> kv in _tiles)
                    {
                        Unpack(kv.Key, out int tx, out int ty);
                        if (tx >= tx0 && tx <= tx1 && ty >= ty0 && ty <= ty1) list.Add(new CoverageTileInfo(tx, ty, kv.Value.Version));
                    }
                }
                else
                {
                    for (int ty = ty0; ty <= ty1; ty++)
                        for (int tx = tx0; tx <= tx1; tx++)
                            if (_tiles.TryGetValue(Pack(tx, ty), out Tile t)) list.Add(new CoverageTileInfo(tx, ty, t.Version));
                }
            }
            return list;
        }

        /// <summary>A copy of a tile's counts, row 0 = southernmost row. Null if the tile is empty.</summary>
        public byte[] CopyTile(int tx, int ty)
        {
            lock (_lock)
            {
                return _tiles.TryGetValue(Pack(tx, ty), out Tile t) ? (byte[])t.Counts.Clone() : null;
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _tiles.Clear();
                _covered = _overlap = _coveredInside = 0;
                _warnCells = _alarmCells = 0;
                _swaths.Clear();
                _swathsComplete = true;
                Dirty = true;
            }
        }

        // ---------------------------------------------------------------- file

        public void Save(string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            lock (_lock)
            {
                using (var w = new BinaryWriter(File.Create(tmp), Encoding.ASCII))
                {
                    w.Write(Magic);
                    w.Write(Plane.OriginLatitude);
                    w.Write(Plane.OriginLongitude);
                    w.Write(CellSize);
                    w.Write(_tiles.Count);
                    foreach (KeyValuePair<long, Tile> kv in _tiles)
                    {
                        Unpack(kv.Key, out int tx, out int ty);
                        w.Write(tx);
                        w.Write(ty);
                        w.Write(kv.Value.Counts);
                        w.Write(kv.Value.Quality != null);
                        if (kv.Value.Quality != null) w.Write(kv.Value.Quality);
                    }
                    w.Write(_swathsComplete);
                    _swaths.Write(w);
                }
                Dirty = false;
            }
            File.Move(tmp, path, true);
        }

        /// <summary>Loads a saved map, or returns null if there is none or it cannot be read.</summary>
        public static CoverageMap Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using (var r = new BinaryReader(File.OpenRead(path), Encoding.ASCII))
                {
                    string magic = r.ReadString();
                    bool v3 = magic == Magic;
                    bool v2 = v3 || magic == MagicV2;
                    if (!v2 && magic != MagicV1) return null;
                    var map = new CoverageMap(r.ReadDouble(), r.ReadDouble());
                    if (Math.Abs(r.ReadDouble() - CellSize) > 1e-9) return null;
                    int n = r.ReadInt32();
                    for (int k = 0; k < n; k++)
                    {
                        int tx = r.ReadInt32(), ty = r.ReadInt32();
                        byte[] counts = r.ReadBytes(TileCells * TileCells);
                        if (counts.Length != TileCells * TileCells) return null;
                        var tile = new Tile { Counts = counts };
                        if (v2 && r.ReadBoolean())
                        {
                            tile.Quality = r.ReadBytes(TileCells * TileCells);
                            if (tile.Quality.Length != TileCells * TileCells) return null;
                            foreach (byte q in tile.Quality)
                            {
                                if (q == QualityWarn) map._warnCells++;
                                else if (q == QualityAlarm) map._alarmCells++;
                            }
                        }
                        map._tiles[Pack(tx, ty)] = tile;
                        foreach (byte b in counts)
                        {
                            if (b > 0) map._covered++;
                            if (b > 1) map._overlap++;
                        }
                    }
                    if (v3)
                    {
                        map._swathsComplete = r.ReadBoolean();
                        map._swaths = CoverageSwaths.Read(r);
                    }
                    else map._swathsComplete = n == 0; // older file: its strips were never recorded
                    return map;
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        // ---------------------------------------------------------------- helpers

        private static long Pack(int tx, int ty) => ((long)tx << 32) | (uint)ty;

        private static void Unpack(long key, out int tx, out int ty)
        {
            tx = (int)(key >> 32);
            ty = (int)(key & 0xFFFFFFFF);
        }

        private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        private sealed class Tile
        {
            public byte[] Counts = new byte[TileCells * TileCells];
            /// <summary>Sowing quality per cell, only for tiles sown with a planter monitor.</summary>
            public byte[] Quality;
            public int Version;
        }
    }
}
