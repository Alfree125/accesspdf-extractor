// AccessPDF Extractor - Copyright (C) 2026 AccessPDF Extractor contributors - GPL-3.0-only
// Lettore per database Microsoft Access (.mdb Jet 4 e .accdb). Sola lettura, nessun driver.
//
// Il formato è documentato dal progetto mdbtools (HACKING.md) e da Jackcess.
//  * pagine da 4096 byte; pagina 0 = intestazione, pagina 2 = MSysObjects;
//  * una tabella ha una pagina di definizione (TDEF, tipo 0x02) e una "usage map"
//    che elenca le sue pagine dati (tipo 0x01). Le pagine liberate possono ancora
//    contenere dati vecchi, quindi si leggono solo le pagine della usage map;
//  * nella tabella degli offset di riga, 0x8000 = riga cancellata,
//    0x4000 = puntatore (4 byte) a una riga spostata su un'altra pagina.
using System.Buffers.Binary;
using System.Text;

namespace AccessPdfExtractor;

public class MdbException : Exception
{
    public MdbException(string msg) : base(msg) { }
}

public class MdbColumn
{
    public string Name = "";
    public int Type, ColNum, VarColNum, FixedOffset, Size, Scale, Precision;
    public bool IsFixed, IsHyperlink, IsAutoNumber;
}

public class MdbTable
{
    public string Name = "";
    public int TdefPage, NumVarCols;
    public List<MdbColumn> Columns = new();
    public byte[] UsageMap = Array.Empty<byte>();
}

public sealed class MdbFile : IDisposable
{
    const int PageSize = 4096;
    const int RowCountOffset = 12;
    const int OffsetMask = 0x1FFF;
    const int RowDeleted = 0x8000;
    const int RowOverflow = 0x4000;

    public const int TBool = 1, TByte = 2, TInt = 3, TLong = 4, TMoney = 5, TFloat = 6, TDouble = 7,
        TDateTime = 8, TBinary = 9, TText = 10, TOle = 11, TMemo = 12, TGuid = 15, TNumeric = 16, TComplex = 18;

    static readonly DateTime AccessEpoch = new(1899, 12, 30);

    readonly FileStream _f;
    readonly Dictionary<int, byte[]> _cache = new();
    readonly int _numPages;
    Dictionary<string, int> _tables;

    public MdbFile(string path)
    {
        try
        {
            _f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new MdbException(Loc.F("Impossibile aprire il file:\n{0}\n\n{1}", path, e.Message));
        }
        try
        {
            var head = ReadRawPage(0);
            var magic = Encoding.ASCII.GetString(head, 4, 15);
            if (magic != "Standard Jet DB" && magic != "Standard ACE DB")
                throw new MdbException(Loc.T("Il file non sembra un database Microsoft Access (.mdb/.accdb)."));
            if (head[0x14] == 0)
                throw new MdbException(Loc.T("Database in formato Access 97 (Jet 3), non supportato.\nAprilo con Access e salvalo in formato 2000-2003 (.mdb) o .accdb."));
            _numPages = (int)(_f.Length / PageSize);
        }
        catch
        {
            _f.Dispose();
            throw;
        }
    }

    public void Dispose() => _f.Dispose();

    static int U16(byte[] b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o));
    static uint U32(byte[] b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o));

    byte[] ReadRawPage(int n)
    {
        var data = new byte[PageSize];
        _f.Seek((long)n * PageSize, SeekOrigin.Begin);
        int got = 0;
        while (got < PageSize)
        {
            int r = _f.Read(data, got, PageSize - got);
            if (r <= 0) break;
            got += r;
        }
        if (got != PageSize)
            throw new MdbException(Loc.F("Pagina {0} incompleta: il file potrebbe essere danneggiato.", n));
        return data;
    }

    byte[] Page(long n)
    {
        if (n <= 0 || n >= _numPages)
            throw new MdbException(Loc.F("Riferimento a pagina non valida ({0}): file danneggiato?", n));
        if (!_cache.TryGetValue((int)n, out var p))
        {
            p = ReadRawPage((int)n);
            if (_cache.Count > 4096) _cache.Clear();      // ~16 MB di cache al massimo
            _cache[(int)n] = p;
        }
        return p;
    }

    /// Testo Jet 4: UTF-16LE, eventualmente in forma "compressa".
    public static string DecodeText(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE)
        {
            var sb = new StringBuilder();
            bool compressed = true;
            int i = 2, n = b.Length;
            while (i < n)
            {
                byte c = b[i];
                if (c == 0) { compressed = !compressed; i++; }
                else if (compressed) { sb.Append((char)c); i++; }
                else if (i + 1 < n) { sb.Append((char)(b[i] | (b[i + 1] << 8))); i += 2; }
                else break;
            }
            return sb.ToString();
        }
        int len = b.Length & ~1;
        return Encoding.Unicode.GetString(b[..len]);
    }

    // -- righe ---------------------------------------------------------------
    static (int start, int end, int flags) RowBounds(byte[] pg, int row)
    {
        int nrows = U16(pg, RowCountOffset);
        if (row >= nrows) throw new MdbException(Loc.T("Indice di riga fuori intervallo: file danneggiato?"));
        int raw = U16(pg, RowCountOffset + 2 + row * 2);
        int start = raw & OffsetMask;
        int end = row == 0 ? PageSize : U16(pg, RowCountOffset + row * 2) & OffsetMask;
        if (start > end || end > PageSize) throw new MdbException(Loc.T("Offset di riga non valido: file danneggiato?"));
        return (start, end, raw & (RowDeleted | RowOverflow));
    }

    byte[] ReadPgRow(uint pgRow)
    {
        var pg = Page(pgRow >> 8);
        var (s, e, _) = RowBounds(pg, (int)(pgRow & 0xFF));
        return pg[s..e];
    }

    // -- definizioni di tabella ---------------------------------------------
    byte[] ReadTdef(int pageNo)
    {
        var pg = Page(pageNo);
        if (pg[0] != 0x02) throw new MdbException(Loc.F("La pagina {0} non è una definizione di tabella.", pageNo));
        var buf = new List<byte>(pg);
        var seen = new HashSet<uint> { (uint)pageNo };
        uint nxt = U32(pg, 4);
        while (nxt != 0)
        {
            if (!seen.Add(nxt)) throw new MdbException(Loc.T("Catena di definizione tabella ciclica: file danneggiato?"));
            var p = Page(nxt);
            buf.AddRange(p.AsSpan(8).ToArray());
            nxt = U32(p, 4);
        }
        return buf.ToArray();
    }

    MdbTable LoadTable(string name, int pageNo)
    {
        var td = ReadTdef(pageNo);
        int numVarCols = U16(td, 43);
        int numCols = U16(td, 45);
        int numRealIdx = (int)U32(td, 51);
        uint usagePtr = U32(td, 55);
        int pos = 63 + numRealIdx * 12;
        var cols = new List<MdbColumn>();
        for (int k = 0; k < numCols; k++)
        {
            int t = td[pos];
            int flags = td[pos + 15];
            bool numeric = t is TNumeric or TMoney or TFloat or TDouble;
            cols.Add(new MdbColumn
            {
                Type = t,
                ColNum = U16(td, pos + 5),
                VarColNum = U16(td, pos + 7),
                FixedOffset = U16(td, pos + 21),
                IsFixed = (flags & 0x01) != 0,
                Size = t == TBool ? 0 : U16(td, pos + 23),
                Scale = numeric ? td[pos + 11] : 0,
                Precision = numeric ? td[pos + 12] : 0,
                IsHyperlink = (flags & 0x80) != 0 && t == TMemo,
                IsAutoNumber = (flags & 0x04) != 0 && t == TLong,       // contatore: identifica la riga
            });
            pos += 25;
        }
        foreach (var c in cols)
        {
            int ln = U16(td, pos);
            c.Name = DecodeText(td.AsSpan(pos + 2, ln));
            pos += 2 + ln;
        }
        cols.Sort((a, b) => a.ColNum.CompareTo(b.ColNum));
        return new MdbTable { Name = name, TdefPage = pageNo, NumVarCols = numVarCols, Columns = cols, UsageMap = ReadPgRow(usagePtr) };
    }

    IEnumerable<long> DataPages(MdbTable table)
    {
        var m = table.UsageMap;
        if (m.Length == 0) yield break;
        if (m[0] == 0)
        {
            long first = U32(m, 1);
            for (int bi = 5; bi < m.Length; bi++)
                if (m[bi] != 0)
                    for (int k = 0; k < 8; k++)
                        if ((m[bi] & (1 << k)) != 0) yield return first + (bi - 5) * 8L + k;
        }
        else if (m[0] == 1)
        {
            long perPage = (PageSize - 4) * 8L;
            for (int j = 0; j < (m.Length - 1) / 4; j++)
            {
                uint mp = U32(m, 1 + 4 * j);
                if (mp == 0) continue;
                var bits = Page(mp);
                for (int bi = 4; bi < bits.Length; bi++)
                    if (bits[bi] != 0)
                        for (int k = 0; k < 8; k++)
                            if ((bits[bi] & (1 << k)) != 0) yield return j * perPage + (bi - 4) * 8L + k;
            }
        }
        else throw new MdbException(Loc.F("Tipo di usage map sconosciuto ({0}).", m[0]));
    }

    // -- decodifica dei valori ---------------------------------------------
    byte[] ReadMemo(byte[] data)
    {
        if (data.Length < 12) return Array.Empty<byte>();
        uint raw = U32(data, 0);
        int length = (int)(raw & 0x3FFFFFFF);
        if ((raw & 0x80000000) != 0)                       // memo contenuto nella riga
            return data[12..Math.Min(data.Length, 12 + length)];
        uint pgRow = U32(data, 4);
        if ((raw & 0x40000000) != 0)                       // memo su una sola pagina LVAL
        {
            var r = ReadPgRow(pgRow);
            return r[..Math.Min(r.Length, length)];
        }
        var outp = new List<byte>();                       // memo su più pagine LVAL concatenate
        int guard = 0;
        while (pgRow != 0 && outp.Count < length)
        {
            var chunk = ReadPgRow(pgRow);
            pgRow = U32(chunk, 0);
            outp.AddRange(chunk.AsSpan(4).ToArray());
            if (++guard > 100000) throw new MdbException(Loc.T("Catena memo troppo lunga: file danneggiato?"));
        }
        return outp.Take(length).ToArray();
    }

    object Convert(MdbColumn col, byte[] d)
    {
        switch (col.Type)
        {
            case TText: return DecodeText(d);
            case TMemo: return DecodeText(ReadMemo(d));
            case TByte: return d[0];
            case TInt: return BinaryPrimitives.ReadInt16LittleEndian(d);
            case TLong: return BinaryPrimitives.ReadInt32LittleEndian(d);
            case TMoney: return BinaryPrimitives.ReadInt64LittleEndian(d) / 10000m;
            case TFloat: return BinaryPrimitives.ReadSingleLittleEndian(d);
            case TDouble: return BinaryPrimitives.ReadDoubleLittleEndian(d);
            case TDateTime:
            {
                double v = BinaryPrimitives.ReadDoubleLittleEndian(d);
                if (double.IsNaN(v) || Math.Abs(v) > 2_900_000) return null;
                long days = (long)Math.Truncate(v);
                double frac = Math.Abs(v - days);
                try { return AccessEpoch.AddDays(days).AddSeconds(Math.Round(frac * 86400)); }
                catch (ArgumentOutOfRangeException) { return null; }
            }
            case TGuid: return "{" + new Guid(d.AsSpan(0, 16)).ToString().ToUpperInvariant() + "}";
            case TNumeric:
            {
                System.Numerics.BigInteger val = 0;
                for (int k = 0; k < 4; k++) val = (val << 32) | U32(d, 1 + 4 * k);
                decimal r;
                try { r = (decimal)val / (decimal)Math.Pow(10, col.Scale); }
                catch (OverflowException) { return null; }
                return (d[0] & 0x80) != 0 ? -r : r;
            }
            case TComplex: return U32(d, 0);
            case TOle:
            case TBinary: return "[dati binari]";
            default: return null;
        }
    }

    List<object> CrackRow(MdbTable table, byte[] row)
    {
        int n = row.Length;
        int numCols = U16(row, 0);
        int maskLen = (numCols + 7) / 8;
        int maskStart = n - maskLen;
        int varCount = 0;
        int[] offs = Array.Empty<int>();
        if (table.NumVarCols > 0)
        {
            varCount = U16(row, n - maskLen - 2);
            offs = new int[varCount + 1];
            for (int i = 0; i <= varCount; i++) offs[i] = U16(row, n - maskLen - 4 - 2 * i);
        }
        int fixedCount = numCols - varCount;
        int fixedFound = 0;
        var values = new List<object>(table.Columns.Count);
        foreach (var col in table.Columns)
        {
            int byteI = col.ColNum / 8, bit = col.ColNum % 8;
            bool present = byteI < maskLen && (row[maskStart + byteI] & (1 << bit)) != 0;
            if (col.Type == TBool) { values.Add(present); continue; }
            byte[] data = null;
            if (col.IsFixed)
            {
                if (fixedFound < fixedCount)
                {
                    int s = col.FixedOffset + 2;
                    data = row[Math.Min(s, n)..Math.Min(s + col.Size, n)];
                    fixedFound++;
                }
            }
            else if (col.VarColNum < varCount)
            {
                int a = offs[col.VarColNum], b = offs[col.VarColNum + 1];
                data = a <= b && b <= n ? row[a..b] : Array.Empty<byte>();
            }
            values.Add(present && data != null ? Convert(col, data) : null);
        }
        return values;
    }

    public IEnumerable<List<object>> IterRows(MdbTable table)
    {
        foreach (long pno in DataPages(table))
        {
            if (pno <= 0 || pno >= _numPages) continue;
            var pg = Page(pno);
            if (pg[0] != 0x01 || U32(pg, 4) != (uint)table.TdefPage) continue;
            int nrows = U16(pg, RowCountOffset);
            for (int r = 0; r < nrows; r++)
            {
                var (s, e, flags) = RowBounds(pg, r);
                if ((flags & RowDeleted) != 0 || e - s < 2) continue;
                byte[] row = (flags & RowOverflow) != 0 ? ReadPgRow(U32(pg, s)) : pg[s..e];
                yield return CrackRow(table, row);
            }
        }
    }

    // -- catalogo -------------------------------------------------------------
    Dictionary<string, int> Catalog()
    {
        if (_tables != null) return _tables;
        var msys = LoadTable("MSysObjects", 2);
        var idx = new Dictionary<string, int>();
        for (int i = 0; i < msys.Columns.Count; i++) idx[msys.Columns[i].Name] = i;
        foreach (var need in new[] { "Id", "Name", "Type", "Flags" })
            if (!idx.ContainsKey(need)) throw new MdbException(Loc.T("Catalogo MSysObjects non leggibile."));
        var tables = new Dictionary<string, int>();
        foreach (var row in IterRows(msys))
        {
            if (row[idx["Type"]] is not short objType || (objType & 0x7F) != 1) continue;
            string name = row[idx["Name"]] as string ?? "";
            long flags = row[idx["Flags"]] is int fl ? (uint)fl : 0;
            if ((flags & 0x80000002) != 0 || name.StartsWith("msys", StringComparison.OrdinalIgnoreCase) || name.StartsWith("~"))
                continue;
            tables[name] = (int)(row[idx["Id"]] is int id ? id & 0x00FFFFFF : 0);
        }
        return _tables = tables;
    }

    public List<string> TableNames() =>
        Catalog().Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

    public MdbTable GetTable(string name)
    {
        var cat = Catalog();
        if (!cat.TryGetValue(name, out int page)) throw new MdbException(Loc.F("Tabella non trovata: {0}", name));
        return LoadTable(name, page);
    }
}
