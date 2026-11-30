using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;

namespace Cirak
{
    /// <summary>QR menüden gelen tek sipariş (sunucu: backend/src/lib/sefim-orders.ts → bridgeOrders).</summary>
    public sealed class QrOrder
    {
        public int Id;
        public string Ext = "";
        public string Table = "";
        public bool Print = true;
        public string ComputerName = "";
        public List<QrLine> Lines = new List<QrLine>();

        public static QrOrder From(Dictionary<string, object> d)
        {
            var o = new QrOrder
            {
                Id = J.Int(J.Get(d, "id")),
                Ext = J.Str(J.Get(d, "ext")),
                Table = J.Str(J.Get(d, "table")),
                Print = J.Get(d, "print") == null || J.Bool(J.Get(d, "print")),
                ComputerName = J.Str(J.Get(d, "computerName")),
            };
            foreach (var x in J.List(J.Get(d, "lines")))
            {
                var l = J.D(x);
                o.Lines.Add(new QrLine
                {
                    Pid = J.Int(J.Get(l, "pid")),
                    Name = J.Str(J.Get(l, "name")),
                    C1 = J.Get(l, "c1") == null ? -1 : J.Int(J.Get(l, "c1")),
                    C2 = J.Get(l, "c2") == null ? -1 : J.Int(J.Get(l, "c2")),
                    Options = J.Str(J.Get(l, "options")),
                    Price = J.Money(J.Get(l, "price")),
                    Qty = Math.Max(1, J.Int(J.Get(l, "qty"))),
                    Comment = J.Str(J.Get(l, "comment")),
                });
            }
            return o;
        }
    }

    public sealed class QrLine
    {
        public int Pid;
        public string Name = "";
        public int C1 = -1;
        public int C2 = -1;
        public string Options = "";
        public double Price;
        public int Qty = 1;
        public string Comment = "";
    }

    /// <summary>
    /// Siparişi Şefim'e, Şefim'in kendi yazdığı gibi yazar (docs/sefim-entegrasyon/SIPARIS-YONU.md → tarif).
    /// Tek işlem: bir adımda hata olursa hiçbir şey yazılmaz. ExtOrderNo sayesinde aynı sipariş iki kez düşmez.
    /// Çırak'ın Şefim'e yazdığı TEK yer burasıdır.
    /// </summary>
    public static class SefimWriter
    {
        public const string User = "QR MENÜ";

        public sealed class WriteError : Exception
        {
            /// <summary>Geçici mi (Şefim kapalı, kilit…) — sunucu birkaç kez daha dener</summary>
            public readonly bool Retry;
            public WriteError(string message, bool retry) : base(message) { Retry = retry; }
        }

        const string Sql = @"
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 10000;
BEGIN TRAN;
DECLARE @h int, @o int, @n int;
SELECT TOP 1 @h = HeaderId FROM Bill WHERE ExtOrderNo = @ext;
IF @h IS NOT NULL BEGIN COMMIT; SELECT @h, 1; RETURN; END
SELECT TOP 1 @h = Id FROM BillHeader WITH (UPDLOCK, HOLDLOCK) WHERE TableNumber = @masa AND BillState = 0 AND BillType = 0 ORDER BY Id DESC;
IF @h IS NULL BEGIN
  SELECT @n = ISNULL(MAX(CASE WHEN ISNUMERIC(DailyBillNumber) = 1 THEN CAST(DailyBillNumber AS int) END), 0) + 1 FROM BillHeader WITH (UPDLOCK, HOLDLOCK) WHERE BeginTime >= CAST(GETDATE() AS date);
  INSERT INTO BillHeader (BillState, BillType, TableNumber, Persons, Fisno, DailyBillNumber, Aktarildi, IsSynced, BeginTime) VALUES (0, 0, @masa, 0, 'no-cashreg', CAST(@n AS nvarchar(20)), 0, 0, GETDATE());
  SET @h = SCOPE_IDENTITY();
END
INSERT INTO OrderHeader (Date, UserName, Aktarildi, IsSynced) VALUES (GETDATE(), @kim, 0, 0);
SET @o = SCOPE_IDENTITY();
{LINES}
IF @print = 1 BEGIN
  DECLARE @pc nvarchar(60) = NULLIF(@pcName, N'');
  IF @pc IS NULL SELECT TOP 1 @pc = ComputerName FROM PrintJob WHERE JobType = 1 AND ISNULL(ComputerName, N'') <> N'' ORDER BY Id DESC;
  INSERT INTO PrintJob (BillHeaderId, OrderHeaderId, JobType, UserName, BillId, Discount, ComputerName, Data, Status, DateCreated, Aktarildi, IsSynced) VALUES (0, @o, 1, @kim, 0, 0, ISNULL(@pc, N'KASA'), N'', 0, GETDATE(), 0, 0);
END
COMMIT;
SELECT @h, 0;";

        const string Line = "INSERT INTO Bill (Date, UserName, ProductName, ProductId, Choice1Id, Choice2Id, Options, Price, Quantity, Comment, HeaderId, OrderId, CampaignDetailId, CampaignFree, CampaignSold, Canceling, OriginalPrice, OrderState, isReady, isSee, ReadyDate, ExtOrderNo, Aktarildi, IsSynced, IsUpdated, Zayi, Ikram, MenuSiraNo, AktarimDurumu) VALUES (GETDATE(), @kim, @n{0}, @p{0}, @a{0}, @b{0}, @op{0}, @pr{0}, @q{0}, @c{0}, @h, @o, 0, 0, 0, 0, @pr{0}, 0, 0, 0, GETDATE(), @ext, 0, 0, 0, 0, 0, 0, 0);";

        /// <summary>SQL metni (testte görülebilsin diye ayrı)</summary>
        public static string BuildSql(int lines)
        {
            var parts = new List<string>();
            for (var i = 0; i < lines; i++) parts.Add(string.Format(Line, i));
            return Sql.Replace("{LINES}", string.Join("\n", parts));
        }

        /// <summary>Doğrulama: yazmadan önce, sunucudan bozuk veri gelirse Şefim'e dokunma.</summary>
        public static string Validate(QrOrder o)
        {
            if (o.Id <= 0 || !o.Ext.StartsWith("QR-", StringComparison.Ordinal)) return "Sipariş numarası geçersiz.";
            if (o.Table.Trim().Length == 0) return "Şefim masa adı boş.";
            if (o.Lines.Count == 0) return "Siparişte ürün yok.";
            if (o.Lines.Count > 60) return "Siparişte çok fazla satır var.";
            foreach (var l in o.Lines)
            {
                if (l.Pid <= 0) return "Ürünün Şefim numarası yok.";
                if (l.Price < 0 || l.Price > 1000000) return "Ürün fiyatı geçersiz.";
                if (l.Qty < 1 || l.Qty > 99) return "Ürün adedi geçersiz.";
            }
            return null;
        }

        static string Cut(string s, int max) => (s ?? "").Length > max ? s.Substring(0, max) : (s ?? "");

        /// <summary>Yazar; Şefim adisyon Id'sini döndürür. Daha önce yazılmışsa aynı Id'yi döndürür (ikinci kez yazmaz).</summary>
        public static int Write(string conn, QrOrder o)
        {
            var bad = Validate(o);
            if (bad != null) throw new WriteError(bad, false);
            try
            {
                using (var db = new SqlConnection(conn))
                {
                    db.Open();
                    using (var c = new SqlCommand(BuildSql(o.Lines.Count), db) { CommandTimeout = 30 })
                    {
                        void P(string name, SqlDbType type, object value, int size = 0)
                        {
                            var p = size > 0 ? new SqlParameter(name, type, size) : new SqlParameter(name, type);
                            p.Value = value ?? DBNull.Value;
                            c.Parameters.Add(p);
                        }
                        P("@masa", SqlDbType.NVarChar, Cut(o.Table.Trim(), 50), 50);
                        P("@kim", SqlDbType.NVarChar, User, 50);
                        P("@ext", SqlDbType.NVarChar, Cut(o.Ext, 50), 50);
                        P("@print", SqlDbType.Bit, o.Print);
                        P("@pcName", SqlDbType.NVarChar, Cut(o.ComputerName, 60), 60);
                        for (var i = 0; i < o.Lines.Count; i++)
                        {
                            var l = o.Lines[i];
                            P("@n" + i, SqlDbType.NVarChar, Cut(l.Name, 100), 100);
                            P("@p" + i, SqlDbType.Int, l.Pid);
                            P("@a" + i, SqlDbType.Int, l.C1 > 0 ? l.C1 : -1);
                            P("@b" + i, SqlDbType.Int, l.C2 > 0 ? l.C2 : -1);
                            P("@op" + i, SqlDbType.NVarChar, Cut(l.Options, 400), 400);
                            P("@pr" + i, SqlDbType.Decimal, (decimal)Math.Round(l.Price, 2));
                            P("@q" + i, SqlDbType.Decimal, (decimal)l.Qty);
                            P("@c" + i, SqlDbType.NVarChar, Cut(l.Comment, 200), 200);
                        }
                        using (var r = c.ExecuteReader())
                        {
                            if (!r.Read()) throw new WriteError("Şefim yazma sonucunu döndürmedi.", true);
                            return J.Int(r.GetValue(0));
                        }
                    }
                }
            }
            catch (WriteError)
            {
                throw;
            }
            catch (SqlException e)
            {
                throw new WriteError(SefimSource.Friendly(e), IsTemporary(e));
            }
        }

        /// <summary>Bağlantı, zaman aşımı, kilit beklemesi, kilitlenme: biraz sonra tekrar denenebilir.</summary>
        public static bool IsTemporary(SqlException e)
        {
            switch (e.Number)
            {
                case -2: case -1: case 2: case 26: case 40: case 53: case 258: case 1205: case 1222: case 4060: case 10053: case 10054: case 10060: case 10061: case 11001: case 18456:
                    return true;
            }
            return false;
        }
    }
}
