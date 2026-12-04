using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;

namespace Cirak
{
    /// <summary>
    /// Şefim veritabanını YALNIZCA OKUR. Hiçbir sorgu yazmaz, adisyonu kilitlemez (READ UNCOMMITTED).
    /// Şefim sürümleri arasında sütun farkı olabilir: sütunlar önce INFORMATION_SCHEMA'dan bulunur, sorgu ona göre kurulur.
    /// </summary>
    public sealed class SefimReader : IDisposable
    {
        static readonly string[] Tables = { "Product", "Choice1", "Choice2", "OptionCats", "Options", "ProductTemplate", "ProductTemplatePrice", "TableGroups" };
        readonly SqlConnection _db;
        Dictionary<string, Dictionary<string, string>> _cols;

        public SefimReader(string conn)
        {
            _db = new SqlConnection(conn);
            _db.Open();
            Exec("SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED; SET LOCK_TIMEOUT 5000;");
        }

        public void Dispose() => _db.Dispose();

        void Exec(string sql)
        {
            using (var c = new SqlCommand(sql, _db)) c.ExecuteNonQuery();
        }

        List<object[]> Rows(string sql, IDictionary<string, object> args = null, int timeout = 30)
        {
            var list = new List<object[]>();
            using (var c = new SqlCommand(sql, _db) { CommandTimeout = timeout })
            {
                if (args != null)
                    foreach (var a in args)
                        c.Parameters.Add(new SqlParameter(a.Key, SqlDbType.NVarChar, 400) { Value = a.Value ?? DBNull.Value });
                using (var r = c.ExecuteReader())
                {
                    while (r.Read())
                    {
                        var row = new object[r.FieldCount];
                        r.GetValues(row);
                        list.Add(row);
                    }
                }
            }
            return list;
        }

        /// <summary>Tablo → (küçük harf sütun adı → gerçek adı)</summary>
        Dictionary<string, Dictionary<string, string>> Columns()
        {
            if (_cols != null) return _cols;
            var args = new Dictionary<string, object>();
            for (var i = 0; i < Tables.Length; i++) args["@t" + i] = Tables[i];
            var rows = Rows($"SELECT TABLE_NAME, COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME IN ({string.Join(",", args.Keys)})", args);
            _cols = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows)
            {
                var t = J.Str(r[0]);
                if (!_cols.TryGetValue(t, out var m)) _cols[t] = m = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                m[J.Str(r[1])] = J.Str(r[1]);
            }
            return _cols;
        }

        bool Has(string table) => Columns().ContainsKey(table);

        /// <summary>Adaylardan tabloda olan ilk sütun, köşeli parantezle ("[Order]") ya da null.</summary>
        string Col(string table, params string[] names)
        {
            if (!Columns().TryGetValue(table, out var m)) return null;
            foreach (var n in names)
                if (m.TryGetValue(n, out var real))
                    return "[" + real.Replace("]", "]]") + "]";
            return null;
        }

        string ColOr(string table, string alias, string fallback, params string[] names)
        {
            var c = Col(table, names);
            return c == null ? fallback : alias + "." + c;
        }

        string DefaultOptionColumn(string table, string alias) =>
            ColOr(table, alias, "NULL", "IsDefault", "DefaultSelected", "IsDefaultSelected", "DefaultSelection", "Default");

        static bool IsDefaultOption(object value) => value is bool flag ? flag : J.Int(value) == 1;

        public List<KeyValuePair<string, int>> Groups()
        {
            if (Col("Product", "ProductGroup") == null) throw new SefimSource.SourceError("Bu bir Şefim veritabanına benzemiyor (ürün tablosu yok).");
            return Rows("SELECT [ProductGroup], COUNT(*) FROM [Product] WHERE [ProductGroup] IS NOT NULL AND LTRIM(RTRIM([ProductGroup])) <> '' GROUP BY [ProductGroup]")
                .Select(r => new KeyValuePair<string, int>(J.Str(r[0]).Trim(), J.Int(r[1])))
                .Where(g => g.Key.Length > 0)
                .GroupBy(g => g.Key)
                .Select(g => new KeyValuePair<string, int>(g.Key, g.Sum(x => x.Value)))
                .ToList();
        }

        public int ProductCount() => J.Int(Rows("SELECT COUNT(*) FROM [Product]")[0][0]);

        /// <summary>Seçili grupların tüm menü verisi.</summary>
        public Raw Read(List<string> serverGroups)
        {
            var raw = new Raw { Groups = Groups(), Scope = serverGroups == null ? null : new List<string>(serverGroups) };
            var wanted = SnapshotBuilder.WantedGroups(raw.Groups.Select(g => g.Key), serverGroups);

            if (Has("ProductTemplate") && Col("ProductTemplate", "Id") != null && Col("ProductTemplate", "Name") != null)
                raw.Templates = Rows("SELECT [Id], [Name] FROM [ProductTemplate]")
                    .Select(r => new KeyValuePair<int, string>(J.Int(r[0]), J.Str(r[1]).Trim()))
                    .Where(t => t.Key > 0 && t.Value.Length > 0)
                    .ToList();

            // Masa grupları (barkod sayfası ve sipariş yönü için): BAHÇE "B-" 24, VIP "PATRON,MÜZİSYEN"
            if (Col("TableGroups", "Name") != null && Col("TableGroups", "Prefix") != null)
                raw.Tables = Rows($"SELECT TOP 200 {ColOr("TableGroups", "t", "0", "Id")}, t.[Name], t.[Prefix], {ColOr("TableGroups", "t", "0", "TableCount")} FROM [TableGroups] t")
                    .Select(r => new TGRow { Id = J.Int(r[0]), Name = J.Str(r[1]).Trim(), Prefix = J.Str(r[2]).Trim(), Count = J.Int(r[3]) })
                    .Where(t => t.Name.Length > 0)
                    .ToList();

            if (wanted.Count == 0) return raw;
            var args = new Dictionary<string, object>();
            for (var i = 0; i < wanted.Count && i < 1000; i++) args["@g" + i] = wanted[i];
            var inGroups = $"p.[ProductGroup] IN ({string.Join(",", args.Keys)})";

            raw.Products = Rows(
                $"SELECT TOP {SnapshotBuilder.MaxProducts + 1} p.[Id], p.[ProductName], p.[ProductGroup], {ColOr("Product", "p", "0", "Price")}, {ColOr("Product", "p", "0", "VatRate")}, {ColOr("Product", "p", "''", "ProductCode")}, {ColOr("Product", "p", "0", "Order")} FROM [Product] p WHERE {inGroups} ORDER BY p.[Id]",
                args)
                .Select(r => new PRow { Id = J.Int(r[0]), Name = J.Str(r[1]), Group = J.Str(r[2]).Trim(), Price = J.Money(r[3], signed: true), Vat = J.Money(r[4]), Code = J.Str(r[5]), Order = J.Int(r[6]) })
                .ToList();

            // Porsiyonlar
            if (Col("Choice1", "Id") != null && Col("Choice1", "ProductId") != null && Col("Choice1", "Name") != null)
                raw.Choice1 = Rows(
                    $"SELECT c.[Id], c.[ProductId], c.[Name], {ColOr("Choice1", "c", "0", "Price")}, {ColOr("Choice1", "c", "0", "Order")}, {DefaultOptionColumn("Choice1", "c")} FROM [Choice1] c INNER JOIN [Product] p ON p.[Id] = c.[ProductId] WHERE {inGroups}",
                    args)
                    .Select(r => new CRow { Id = J.Int(r[0]), ProductId = J.Int(r[1]), Name = J.Str(r[2]), Price = J.Money(r[3]), Order = J.Int(r[4]), IsDefault = IsDefaultOption(r[5]) })
                    .Where(c => c.Id > 0 && c.Name.Trim().Length > 0)
                    .ToList();
            if (Col("Choice2", "Id") != null && Col("Choice2", "Choice1Id") != null && Col("Choice2", "Name") != null && Col("Choice2", "ProductId") != null)
                raw.Choice2 = Rows(
                    $"SELECT c.[Id], c.[ProductId], c.[Choice1Id], c.[Name], {ColOr("Choice2", "c", "0", "Price")}, {ColOr("Choice2", "c", "0", "Order")}, {DefaultOptionColumn("Choice2", "c")} FROM [Choice2] c INNER JOIN [Product] p ON p.[Id] = c.[ProductId] WHERE {inGroups}",
                    args)
                    .Select(r => new CRow { Id = J.Int(r[0]), ProductId = J.Int(r[1]), Choice1Id = J.Int(r[2]), Name = J.Str(r[3]), Price = J.Money(r[4], signed: true), Order = J.Int(r[5]), IsDefault = IsDefaultOption(r[6]) })
                    .Where(c => c.Id > 0 && c.Name.Trim().Length > 0)
                    .ToList();

            ReadOptions(raw, inGroups, args);

            // Fiyat şablonları (paket fiyatı vb.)
            if (Col("ProductTemplatePrice", "TemplateId") != null && Col("ProductTemplatePrice", "ProductId") != null && Col("ProductTemplatePrice", "Price") != null)
            {
                var opt = Col("ProductTemplatePrice", "OptionsId");
                raw.TemplatePrices = Rows(
                    $"SELECT t.[TemplateId], t.[ProductId], {ColOr("ProductTemplatePrice", "t", "0", "Choice1Id")}, {ColOr("ProductTemplatePrice", "t", "0", "Choice2Id")}, t.[Price] FROM [ProductTemplatePrice] t INNER JOIN [Product] p ON p.[Id] = t.[ProductId] WHERE {inGroups}{(opt == null ? "" : $" AND (t.{opt} IS NULL OR t.{opt} = 0)")}",
                    args)
                    .Select(r => new TRow { T = J.Int(r[0]), ProductId = J.Int(r[1]), C1 = J.Int(r[2]), C2 = J.Int(r[3]), P = J.Money(r[4]) })
                    .Where(t => t.T > 0)
                    .ToList();
            }
            return raw;
        }

        /// <summary>
        /// Seçenekler (Options) tablosunun sütunları Şefim sürümüne göre değişebiliyor; bilinen adlar sırayla denenir.
        /// Tanınmazsa seçenekler atlanır ve panelde not görünür (ürün/fiyat yine gelir).
        /// </summary>
        void ReadOptions(Raw raw, string inGroups, Dictionary<string, object> args)
        {
            if (Col("OptionCats", "Id") != null && Col("OptionCats", "ProductId") != null && Col("OptionCats", "Name") != null)
                raw.OptionCats = Rows(
                    $"SELECT o.[Id], o.[ProductId], o.[Name], {ColOr("OptionCats", "o", "0", "MinSelections")}, {ColOr("OptionCats", "o", "0", "MaxSelections")}, {ColOr("OptionCats", "o", "0", "Order")} FROM [OptionCats] o INNER JOIN [Product] p ON p.[Id] = o.[ProductId] WHERE {inGroups}",
                    args)
                    .Select(r => new OCat { Key = "c" + J.Int(r[0]), ProductId = J.Int(r[1]), Name = J.Str(r[2]), Min = J.Int(r[3]), Max = J.Int(r[4]), Order = J.Int(r[5]) })
                    .ToList();
            if (!Has("Options")) return;

            var pid = Col("Options", "ProductId");
            var pname = Col("Options", "ProductName");
            var name = Col("Options", "Name", "OptionName", "OptionsName", "Option", "Title");
            var price = Col("Options", "Price");
            var catId = Col("Options", "OptionCatId", "OptionCatsId", "OptionCategoryId", "CatId", "CategoryId");
            var quantitative = Col("Options", "Quantitative");
            var catName = Col("Options", "Category", "CategoryName", "OptionCat", "OptionCategory", "CatName", "GroupName");
            var id = Col("Options", "Id");
            var order = Col("Options", "Order");
            if (name == null || (pid == null && pname == null))
            {
                var seen = string.Join(", ", Columns()["Options"].Values.OrderBy(x => x).Take(20));
                raw.Notes.Add($"Şefim seçenekleri (Options) tanınmadı, atlandı. Sütunlar: {seen}");
                return;
            }
            var join = pid != null ? $"p.[Id] = o.{pid}" : $"p.[ProductName] = o.{pname}";
            var rows = Rows(
                $"SELECT TOP 20000 p.[Id], {(id == null ? "0" : "o." + id)}, o.{name}, {(price == null ? "0" : "o." + price)}, {(catId == null ? "NULL" : "o." + catId)}, {(catName == null ? "NULL" : "o." + catName)}, {(order == null ? "0" : "o." + order)}, {(quantitative == null ? "0" : "o." + quantitative)}, {DefaultOptionColumn("Options", "o")} FROM [Options] o INNER JOIN [Product] p ON {join} WHERE {inGroups}",
                args,
                60);
            var categoriesByProduct = raw.OptionCats.ToLookup(c => c.ProductId);
            var n = 0;
            foreach (var r in rows)
            {
                var optName = J.Str(r[2]).Trim();
                if (optName.Length == 0) continue;
                var cid = J.Int(r[4]);
                var cname = J.Str(r[5]).Trim();
                var productId = J.Int(r[0]);
                var category = SnapshotBuilder.FindOptionCategory(categoriesByProduct[productId], cid, cname);
                var key = category?.Key ?? (cid > 0 ? "c" + cid : cname.Length > 0 ? "n" + cname : "all");
                var oid = J.Int(r[1]);
                raw.Options.Add(new ORow
                {
                    ProductId = productId,
                    Id = oid > 0 ? oid.ToString() : "x" + (++n),
                    Name = optName,
                    Price = J.Money(r[3], signed: true),
                    IsDefault = IsDefaultOption(r[8]),
                    Quantitative = r[7] is bool flag ? flag : J.Int(r[7]) != 0,
                    CatKey = key,
                    CatName = cname,
                    Order = J.Int(r[6]),
                });
            }
            if (rows.Count >= 20000) raw.Notes.Add("Seçenek sayısı çok fazla; ilk 20.000 seçenek gönderildi.");
        }

        /// <summary>Teşhis: hangi tablolar/sütunlar bulundu, kaç satır var (veri içeriği yok).</summary>
        public Dictionary<string, object> Diagnose()
        {
            var tables = new List<object>();
            foreach (var t in Tables)
            {
                var has = Has(t);
                var count = has ? J.Int(Rows($"SELECT COUNT(*) FROM [{t}]")[0][0]) : 0;
                tables.Add(new Dictionary<string, object>
                {
                    ["name"] = t,
                    ["found"] = has,
                    ["rows"] = count,
                    ["columns"] = has ? Columns()[t].Values.OrderBy(x => x).ToList() : new List<string>(),
                });
            }
            var version = J.Str(Rows("SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(64))")[0][0]);
            return new Dictionary<string, object> { ["sqlVersion"] = version, ["tables"] = tables };
        }
    }
}
