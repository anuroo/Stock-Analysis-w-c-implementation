using System.Data;
using System.Globalization;
using System.Text.Json;
using CsvHelper;
using ExcelDataReader;

namespace Backend;

public class SectorRow
{
    public string Sector { get; set; } = string.Empty;
    public double? RelativePerformance { get; set; }
    public double? SectorRsi { get; set; }
    public double? NiftyRsi { get; set; }
    public bool Outperforming { get; set; }
}

public class StockRow
{
    public string Stock { get; set; } = string.Empty;
    public string Sector { get; set; } = "Unmapped";
    public double? RelativePerformance { get; set; }
    public double? StockRsi { get; set; }
    public double? NiftyRsi { get; set; }
    public bool Outperforming { get; set; }
}

public static class DataLoader
{
    private static readonly string RootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
    private static readonly string SectorsDir = Path.Combine(RootDir, "Sectors");
    private static readonly string Nifty500Dir = Path.Combine(RootDir, "Nifty 500");
    private static readonly string[] SectorMappingFiles =
    {
        Path.Combine(RootDir, "sector_mapping.csv"),
        Path.Combine(RootDir, "sector_mapping.xlsx"),
        Path.Combine(RootDir, "sector_mapping.json"),
    };

    private static string Lower(string s) => s.Trim().ToLowerInvariant();

    private static string? FindCol(IEnumerable<string> columns, params string[][] keywordSets)
    {
        var cols = columns.ToList();
        var lowerCols = cols.ToDictionary(c => c, c => Lower(c));

        foreach (var keywords in keywordSets)
        {
            var target = Lower(string.Join(" ", keywords));
            foreach (var c in cols)
            {
                if (Lower(c) == target) return c;
            }
        }

        foreach (var keywords in keywordSets)
        {
            foreach (var (col, lc) in lowerCols)
            {
                if (keywords.All(k => lc.Contains(k))) return col;
            }
        }

        return null;
    }

    private static DataTable ReadTable(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".csv") return ReadCsv(path);
        if (ext == ".json") return ReadJson(path);
        if (ext is ".xlsx" or ".xls") return ReadExcel(path);
        throw new InvalidOperationException($"Unsupported file: {path}");
    }

    private static DataTable ReadExcel(string path)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = ExcelReaderFactory.CreateReader(stream);
        var result = reader.AsDataSet();
        var table = result.Tables.Cast<DataTable>().FirstOrDefault();
        if (table == null) throw new InvalidOperationException("Excel file is empty");
        return table;
    }

    private static DataTable ReadCsv(string path)
    {
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, CultureInfo.InvariantCulture);
        using var dr = new CsvDataReader(csv);
        var table = new DataTable();
        table.Load(dr);
        return table;
    }

    private static DataTable ReadJson(string path)
    {
        var json = File.ReadAllText(path);
        var doc = JsonDocument.Parse(json);
        var table = new DataTable();

        if (doc.RootElement.ValueKind != JsonValueKind.Array) return table;
        var first = doc.RootElement.EnumerateArray().FirstOrDefault();
        if (first.ValueKind != JsonValueKind.Object) return table;

        foreach (var prop in first.EnumerateObject())
        {
            table.Columns.Add(prop.Name);
        }

        foreach (var row in doc.RootElement.EnumerateArray())
        {
            var dr = table.NewRow();
            foreach (var prop in row.EnumerateObject())
            {
                dr[prop.Name] = prop.Value.ToString();
            }
            table.Rows.Add(dr);
        }

        return table;
    }

    private static double? ToDouble(object? value)
    {
        if (value == null) return null;
        if (double.TryParse(value.ToString(), out var parsed)) return parsed;
        return null;
    }

    private static string? PickFirstFile(string folder, params string[] patterns)
    {
        foreach (var pattern in patterns)
        {
            var files = Directory.GetFiles(folder, pattern);
            if (files.Length > 0) return files.OrderBy(f => f).First();
        }
        return null;
    }

    private static string? SectorSourceFile()
    {
        var allDir = Path.Combine(SectorsDir, "All Sectors");
        if (!Directory.Exists(allDir)) return null;
        return PickFirstFile(allDir, "*.xlsx", "*.xls", "*.csv", "*.json");
    }

    private static string? Nifty500SourceFile()
    {
        if (!Directory.Exists(Nifty500Dir)) return null;
        var preferred = Directory.GetFiles(Nifty500Dir, "*NIFTY50*.xlsx");
        if (preferred.Length > 0) return preferred.OrderBy(f => f).First();
        return PickFirstFile(Nifty500Dir, "*.xlsx", "*.xls", "*.csv", "*.json");
    }

    private static Dictionary<string, string> BuildSectorMap()
    {
        var mapping = new Dictionary<string, string>();
        var mappingFile = SectorMappingFiles.FirstOrDefault(File.Exists);

        if (mappingFile != null)
        {
            try
            {
                var mapTable = ReadTable(mappingFile);
                var symbolCol = FindCol(mapTable.Columns.Cast<DataColumn>().Select(c => c.ColumnName), new[] { "symbol" }, new[] { "stock" }, new[] { "name" });
                var yahooCol = FindCol(mapTable.Columns.Cast<DataColumn>().Select(c => c.ColumnName), new[] { "yahoo" }, new[] { "ticker" });
                var sectorCol = FindCol(mapTable.Columns.Cast<DataColumn>().Select(c => c.ColumnName), new[] { "sector" });

                if (sectorCol != null)
                {
                    foreach (DataRow row in mapTable.Rows)
                    {
                        var sector = row[sectorCol]?.ToString()?.Trim();
                        if (string.IsNullOrWhiteSpace(sector)) continue;

                        if (symbolCol != null)
                        {
                            var symbol = row[symbolCol]?.ToString()?.Trim();
                            if (!string.IsNullOrWhiteSpace(symbol)) mapping[symbol] = sector;
                        }

                        if (yahooCol != null)
                        {
                            var yahoo = row[yahooCol]?.ToString()?.Trim();
                            if (!string.IsNullOrWhiteSpace(yahoo)) mapping[yahoo] = sector;
                        }
                    }
                }
            }
            catch
            {
                // ignore mapping file errors
            }
        }

        if (!Directory.Exists(SectorsDir)) return mapping;

        foreach (var sectorDir in Directory.GetDirectories(SectorsDir))
        {
            var name = Path.GetFileName(sectorDir);
            if (name == "All Sectors") continue;
            var files = Directory.GetFiles(sectorDir, "*Stocks*.*");
            if (files.Length == 0) continue;

            try
            {
                var table = ReadTable(files.OrderBy(f => f).First());
                var symbolCol = FindCol(table.Columns.Cast<DataColumn>().Select(c => c.ColumnName), new[] { "symbol" }, new[] { "stock" }, new[] { "name" });
                var yahooCol = FindCol(table.Columns.Cast<DataColumn>().Select(c => c.ColumnName), new[] { "yahoo" }, new[] { "ticker" });

                foreach (DataRow row in table.Rows)
                {
                    if (symbolCol != null)
                    {
                        var symbol = row[symbolCol]?.ToString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(symbol) && !mapping.ContainsKey(symbol))
                            mapping[symbol] = name;
                    }
                    if (yahooCol != null)
                    {
                        var yahoo = row[yahooCol]?.ToString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(yahoo) && !mapping.ContainsKey(yahoo))
                            mapping[yahoo] = name;
                    }
                }
            }
            catch
            {
                // ignore sector parsing errors
            }
        }

        return mapping;
    }

    public static List<SectorRow> LoadSectors()
    {
        var path = SectorSourceFile();
        if (path == null) return new List<SectorRow>();

        var table = ReadTable(path);
        var cols = table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList();

        var sectorCol = FindCol(cols, new[] { "sector" }, new[] { "sector name" }, new[] { "name" });
        var relCol = FindCol(cols, new[] { "relchange", "6m" }, new[] { "excessreturn", "6m" }, new[] { "relative", "performance" });
        var sectorRsiCol = FindCol(cols, new[] { "rsi14", "sector" }, new[] { "rsi", "sector" });
        var indexRsiCol = FindCol(cols, new[] { "rsi14", "index" }, new[] { "rsi", "index" }, new[] { "rsi", "benchmark" });

        if (relCol == null)
        {
            var sectorReturn = FindCol(cols, new[] { "sectorreturn" }, new[] { "sector return" });
            var indexReturn = FindCol(cols, new[] { "indexreturn" }, new[] { "index return" });
            if (sectorReturn != null && indexReturn != null)
            {
                relCol = "__relperf";
                table.Columns.Add(relCol);
                foreach (DataRow row in table.Rows)
                {
                    var rel = ToDouble(row[sectorReturn]) - ToDouble(row[indexReturn]);
                    row[relCol] = rel ?? 0;
                }
            }
        }

        var sectors = new List<SectorRow>();
        foreach (DataRow row in table.Rows)
        {
            var name = sectorCol != null ? row[sectorCol]?.ToString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(name)) continue;

            var rel = relCol != null ? ToDouble(row[relCol]) : null;
            var sectorRsi = sectorRsiCol != null ? ToDouble(row[sectorRsiCol]) : null;
            var indexRsi = indexRsiCol != null ? ToDouble(row[indexRsiCol]) : null;

            var outperforming = rel.HasValue && rel > 0 && sectorRsi.HasValue && indexRsi.HasValue && sectorRsi > indexRsi;

            sectors.Add(new SectorRow
            {
                Sector = name,
                RelativePerformance = rel,
                SectorRsi = sectorRsi,
                NiftyRsi = indexRsi,
                Outperforming = outperforming
            });
        }

        return sectors;
    }

    public static List<StockRow> LoadStocks()
    {
        var path = Nifty500SourceFile();
        if (path == null) return new List<StockRow>();

        var table = ReadTable(path);
        var cols = table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList();
        var sectorMap = BuildSectorMap();

        var symbolCol = FindCol(cols, new[] { "symbol" }, new[] { "stock" }, new[] { "name" });
        var yahooCol = FindCol(cols, new[] { "yahoo" }, new[] { "ticker" });
        var relCol = FindCol(cols, new[] { "relchange", "6m" }, new[] { "excessreturn", "6m" }, new[] { "relative", "performance" });
        var stockRsiCol = FindCol(cols, new[] { "rsi14", "stock" }, new[] { "rsi", "stock" });
        var indexRsiCol = FindCol(cols, new[] { "rsi14", "benchmark" }, new[] { "rsi", "benchmark" }, new[] { "rsi", "index" });

        if (relCol == null)
        {
            var stockReturn = FindCol(cols, new[] { "stockreturn" }, new[] { "stock return" });
            var indexReturn = FindCol(cols, new[] { "benchmarkreturn" }, new[] { "indexreturn" });
            if (stockReturn != null && indexReturn != null)
            {
                relCol = "__relperf";
                table.Columns.Add(relCol);
                foreach (DataRow row in table.Rows)
                {
                    var rel = ToDouble(row[stockReturn]) - ToDouble(row[indexReturn]);
                    row[relCol] = rel ?? 0;
                }
            }
        }

        var stocks = new List<StockRow>();
        foreach (DataRow row in table.Rows)
        {
            var symbol = symbolCol != null ? row[symbolCol]?.ToString()?.Trim() : null;
            var yahoo = yahooCol != null ? row[yahooCol]?.ToString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(symbol) && string.IsNullOrWhiteSpace(yahoo)) continue;

            var rel = relCol != null ? ToDouble(row[relCol]) : null;
            var stockRsi = stockRsiCol != null ? ToDouble(row[stockRsiCol]) : null;
            var indexRsi = indexRsiCol != null ? ToDouble(row[indexRsiCol]) : null;

            var sector = (yahoo != null && sectorMap.TryGetValue(yahoo, out var s1)) ? s1 :
                (symbol != null && sectorMap.TryGetValue(symbol, out var s2) ? s2 : "Unmapped");

            var outperforming = rel.HasValue && rel > 0 && stockRsi.HasValue && indexRsi.HasValue && stockRsi > indexRsi;

            stocks.Add(new StockRow
            {
                Stock = symbol ?? yahoo!,
                Sector = sector,
                RelativePerformance = rel,
                StockRsi = stockRsi,
                NiftyRsi = indexRsi,
                Outperforming = outperforming
            });
        }

        return stocks;
    }
}
