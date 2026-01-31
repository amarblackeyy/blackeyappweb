using Microsoft.AspNetCore.Mvc;
using System.Data;
using System.Data.SqlClient;

namespace ReportsAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ReportsController : ControllerBase
    {
        private string GetConnectionString() => AuthController.GetConnectionString();

        // ═══════════════════════════════════════════════════════════
        // اختبار الاتصال
        // ═══════════════════════════════════════════════════════════
        [HttpGet("test")]
        public IActionResult Test()
        {
            try
            {
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM Sales", conn);
                var count = cmd.ExecuteScalar();
                return Ok(new { success = true, message = "متصل", salesCount = count });
            }
            catch (Exception ex)
            {
                return Ok(new { success = false, message = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // لوحة التحكم
        // ═══════════════════════════════════════════════════════════
        [HttpGet("dashboard")]
        public IActionResult Dashboard()
        {
            try
            {
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();
                
                var salesCmd = new SqlCommand(@"
                    SELECT COUNT(*) AS InvoiceCount, 
                           ISNULL(SUM(TotalAmount),0) AS TotalSales,
                           ISNULL(SUM(CashAmount),0) AS CashSales, 
                           ISNULL(SUM(CardAmount),0) AS CardSales,
                           ISNULL(SUM(PaidAmount),0) AS PaidAmount,
                           ISNULL(SUM(RemainingAmount),0) AS RemainingAmount
                    FROM Sales WHERE CAST(SaleDate AS DATE) = CAST(GETDATE() AS DATE)", conn);
                
                using var reader = salesCmd.ExecuteReader();
                var sales = new Dictionary<string, object>();
                if (reader.Read())
                {
                    sales["InvoiceCount"] = reader["InvoiceCount"];
                    sales["TotalSales"] = reader["TotalSales"];
                    sales["CashSales"] = reader["CashSales"];
                    sales["CardSales"] = reader["CardSales"];
                    sales["PaidAmount"] = reader["PaidAmount"];
                    sales["RemainingAmount"] = reader["RemainingAmount"];
                }
                reader.Close();

                var lowCmd = new SqlCommand("SELECT COUNT(*) FROM Items WHERE Quantity <= 10 AND Quantity > 0", conn);
                var lowStock = lowCmd.ExecuteScalar();

                var expCmd = new SqlCommand("SELECT ISNULL(SUM(Amount),0) FROM StoreExpenses WHERE CAST(ExpenseDate AS DATE) = CAST(GETDATE() AS DATE)", conn);
                var expenses = expCmd.ExecuteScalar();

                return Ok(new { Sales = sales, LowStock = lowStock, Expenses = expenses });
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // المبيعات
        // ═══════════════════════════════════════════════════════════
        [HttpGet("sales/range")]
        public IActionResult SalesRange([FromQuery] string? from = null, [FromQuery] string? to = null)
        {
            try
            {
                var list = new List<Dictionary<string, object>>();
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();

                var fromDate = string.IsNullOrEmpty(from) ? DateTime.Today.ToString("yyyy-MM-dd") : from;
                var toDate = string.IsNullOrEmpty(to) ? DateTime.Today.ToString("yyyy-MM-dd") : to;

                var cmd = new SqlCommand($@"
                    SELECT SaleID, ISNULL(InvoiceNumber, SaleID) AS InvoiceNumber, 
                           SaleDate, ISNULL(CustomerName, N'زبون نقدي') AS CustomerName,
                           ISNULL(TotalAmount,0) AS TotalAmount, ISNULL(PaidAmount,0) AS PaidAmount,
                           ISNULL(RemainingAmount,0) AS RemainingAmount,
                           ISNULL(PaymentMethod, N'نقدي') AS PaymentMethod
                    FROM Sales 
                    WHERE CAST(SaleDate AS DATE) BETWEEN '{fromDate}' AND '{toDate}'
                    ORDER BY SaleDate DESC", conn);
                
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new Dictionary<string, object>
                    {
                        ["SaleID"] = reader["SaleID"],
                        ["InvoiceNumber"] = reader["InvoiceNumber"],
                        ["SaleDate"] = reader["SaleDate"],
                        ["CustomerName"] = reader["CustomerName"],
                        ["TotalAmount"] = reader["TotalAmount"],
                        ["PaidAmount"] = reader["PaidAmount"],
                        ["RemainingAmount"] = reader["RemainingAmount"],
                        ["PaymentMethod"] = reader["PaymentMethod"]
                    });
                }
                return Ok(list);
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // المخزون
        // ═══════════════════════════════════════════════════════════
        [HttpGet("inventory")]
        public IActionResult Inventory()
        {
            try
            {
                var list = new List<Dictionary<string, object>>();
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();
                
                var cmd = new SqlCommand(@"
                    SELECT i.Barcode, i.ItemName, 
                           ISNULL(c.CategoryName, N'عام') AS CategoryName,
                           i.Quantity, ISNULL(i.PurchasePrice,0) AS PurchasePrice,
                           ISNULL(i.SellingPrice,0) AS SellingPrice,
                           (i.Quantity * ISNULL(i.PurchasePrice,0)) AS StockValue,
                           CASE WHEN i.Quantity <= 10 THEN 1 ELSE 0 END AS IsLowStock
                    FROM Items i LEFT JOIN Categories c ON i.CategoryID = c.CategoryID
                    ORDER BY i.ItemName", conn);
                
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new Dictionary<string, object>
                    {
                        ["Barcode"] = reader["Barcode"],
                        ["ItemName"] = reader["ItemName"],
                        ["CategoryName"] = reader["CategoryName"],
                        ["Quantity"] = reader["Quantity"],
                        ["PurchasePrice"] = reader["PurchasePrice"],
                        ["SellingPrice"] = reader["SellingPrice"],
                        ["StockValue"] = reader["StockValue"],
                        ["IsLowStock"] = reader["IsLowStock"]
                    });
                }
                return Ok(list);
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // الديون
        // ═══════════════════════════════════════════════════════════
        [HttpGet("debts")]
        public IActionResult Debts()
        {
            try
            {
                var list = new List<Dictionary<string, object>>();
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();
                
                var cmd = new SqlCommand(@"
                    SELECT ISNULL(CustomerName, N'زبون') AS CustomerName,
                           SUM(ISNULL(RemainingAmount,0)) AS TotalDebt,
                           COUNT(*) AS InvoiceCount
                    FROM Sales WHERE RemainingAmount > 0
                    GROUP BY CustomerName ORDER BY TotalDebt DESC", conn);
                
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new Dictionary<string, object>
                    {
                        ["CustomerName"] = reader["CustomerName"],
                        ["TotalDebt"] = reader["TotalDebt"],
                        ["InvoiceCount"] = reader["InvoiceCount"]
                    });
                }
                return Ok(list);
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // كشف حساب العميل
        // ═══════════════════════════════════════════════════════════
        [HttpGet("customer-statement/{customerName}")]
        public IActionResult CustomerStatement(string customerName, [FromQuery] string? from = null, [FromQuery] string? to = null)
        {
            try
            {
                var list = new List<Dictionary<string, object>>();
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();

                var fromDate = string.IsNullOrEmpty(from) ? "2020-01-01" : from;
                var toDate = string.IsNullOrEmpty(to) ? DateTime.Today.ToString("yyyy-MM-dd") : to;

                var cmd = new SqlCommand($@"
                    SELECT 'فاتورة' AS Type, SaleID AS RefID, SaleDate AS TransDate,
                           TotalAmount AS Debit, 0 AS Credit, N'فاتورة مبيعات' AS Description
                    FROM Sales 
                    WHERE CustomerName = @CustomerName AND SaleDate BETWEEN '{fromDate}' AND '{toDate}'
                    
                    UNION ALL
                    
                    SELECT 'سداد' AS Type, p.PaymentID AS RefID, p.PaymentDate AS TransDate,
                           0 AS Debit, p.AmountPaid AS Credit, ISNULL(p.Notes, N'سداد') AS Description
                    FROM Payments p
                    INNER JOIN Sales s ON p.SaleID = s.SaleID
                    WHERE s.CustomerName = @CustomerName AND p.PaymentDate BETWEEN '{fromDate}' AND '{toDate}'
                    
                    ORDER BY TransDate", conn);

                cmd.Parameters.AddWithValue("@CustomerName", customerName);
                
                decimal balance = 0;
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var debit = Convert.ToDecimal(reader["Debit"]);
                    var credit = Convert.ToDecimal(reader["Credit"]);
                    balance += debit - credit;

                    list.Add(new Dictionary<string, object>
                    {
                        ["Type"] = reader["Type"],
                        ["RefID"] = reader["RefID"],
                        ["TransDate"] = reader["TransDate"],
                        ["Debit"] = debit,
                        ["Credit"] = credit,
                        ["Balance"] = balance,
                        ["Description"] = reader["Description"]
                    });
                }

                return Ok(new { 
                    customerName, 
                    transactions = list,
                    totalDebit = list.Sum(x => Convert.ToDecimal(x["Debit"])),
                    totalCredit = list.Sum(x => Convert.ToDecimal(x["Credit"])),
                    finalBalance = balance
                });
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // المصروفات
        // ═══════════════════════════════════════════════════════════
        [HttpGet("expenses")]
        public IActionResult Expenses([FromQuery] string? from = null, [FromQuery] string? to = null)
        {
            try
            {
                var list = new List<Dictionary<string, object>>();
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();

                var fromDate = string.IsNullOrEmpty(from) ? DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd") : from;
                var toDate = string.IsNullOrEmpty(to) ? DateTime.Today.ToString("yyyy-MM-dd") : to;

                var cmd = new SqlCommand($@"
                    SELECT ExpenseID, Description, Amount, ExpenseDate, 
                           ISNULL(PaymentMethod, N'نقدي') AS PaymentMethod
                    FROM StoreExpenses 
                    WHERE CAST(ExpenseDate AS DATE) BETWEEN '{fromDate}' AND '{toDate}'
                    ORDER BY ExpenseDate DESC", conn);
                
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new Dictionary<string, object>
                    {
                        ["ExpenseID"] = reader["ExpenseID"],
                        ["Description"] = reader["Description"],
                        ["Amount"] = reader["Amount"],
                        ["ExpenseDate"] = reader["ExpenseDate"],
                        ["PaymentMethod"] = reader["PaymentMethod"]
                    });
                }
                return Ok(list);
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // المشتريات
        // ═══════════════════════════════════════════════════════════
        [HttpGet("purchases")]
        public IActionResult Purchases([FromQuery] string? from = null, [FromQuery] string? to = null)
        {
            try
            {
                var list = new List<Dictionary<string, object>>();
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();

                var fromDate = string.IsNullOrEmpty(from) ? DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd") : from;
                var toDate = string.IsNullOrEmpty(to) ? DateTime.Today.ToString("yyyy-MM-dd") : to;

                var cmd = new SqlCommand($@"
                    SELECT p.PurchaseID, p.PurchaseDate, 
                           ISNULL(s.SupplierName, N'مورد') AS SupplierName,
                           p.TotalAmount, p.PaidAmount, 
                           (p.TotalAmount - p.PaidAmount) AS Balance
                    FROM Purchases p
                    LEFT JOIN Suppliers s ON p.SupplierID = s.SupplierID
                    WHERE CAST(p.PurchaseDate AS DATE) BETWEEN '{fromDate}' AND '{toDate}'
                    ORDER BY p.PurchaseDate DESC", conn);
                
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new Dictionary<string, object>
                    {
                        ["PurchaseID"] = reader["PurchaseID"],
                        ["PurchaseDate"] = reader["PurchaseDate"],
                        ["SupplierName"] = reader["SupplierName"],
                        ["TotalAmount"] = reader["TotalAmount"],
                        ["PaidAmount"] = reader["PaidAmount"],
                        ["Balance"] = reader["Balance"]
                    });
                }
                return Ok(list);
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // الأرباح
        // ═══════════════════════════════════════════════════════════
        [HttpGet("profits")]
        public IActionResult Profits([FromQuery] string? from = null, [FromQuery] string? to = null)
        {
            try
            {
                var list = new List<Dictionary<string, object>>();
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();

                var fromDate = string.IsNullOrEmpty(from) ? DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd") : from;
                var toDate = string.IsNullOrEmpty(to) ? DateTime.Today.ToString("yyyy-MM-dd") : to;

                var cmd = new SqlCommand($@"
                    SELECT CAST(s.SaleDate AS DATE) AS SaleDate,
                           SUM(sd.Total) AS TotalSales,
                           SUM(sd.Quantity * ISNULL(i.PurchasePrice,0)) AS TotalCost,
                           SUM(sd.Total) - SUM(sd.Quantity * ISNULL(i.PurchasePrice,0)) AS Profit
                    FROM SaleDetails sd
                    INNER JOIN Sales s ON sd.SaleID = s.SaleID
                    LEFT JOIN Items i ON sd.Barcode = i.Barcode
                    WHERE CAST(s.SaleDate AS DATE) BETWEEN '{fromDate}' AND '{toDate}'
                    GROUP BY CAST(s.SaleDate AS DATE)
                    ORDER BY SaleDate", conn);
                
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new Dictionary<string, object>
                    {
                        ["SaleDate"] = reader["SaleDate"],
                        ["TotalSales"] = reader["TotalSales"],
                        ["TotalCost"] = reader["TotalCost"],
                        ["Profit"] = reader["Profit"]
                    });
                }
                return Ok(list);
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // الأكثر مبيعاً
        // ═══════════════════════════════════════════════════════════
        [HttpGet("top-selling")]
        public IActionResult TopSelling([FromQuery] int top = 10, [FromQuery] string? from = null, [FromQuery] string? to = null)
        {
            try
            {
                var list = new List<Dictionary<string, object>>();
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();

                var fromDate = string.IsNullOrEmpty(from) ? DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd") : from;
                var toDate = string.IsNullOrEmpty(to) ? DateTime.Today.ToString("yyyy-MM-dd") : to;

                var cmd = new SqlCommand($@"
                    SELECT TOP {top} sd.Barcode, sd.ProductName,
                           SUM(sd.Quantity) AS TotalQty,
                           SUM(sd.Total) AS TotalSales,
                           COUNT(DISTINCT sd.SaleID) AS InvoiceCount
                    FROM SaleDetails sd
                    INNER JOIN Sales s ON sd.SaleID = s.SaleID
                    WHERE CAST(s.SaleDate AS DATE) BETWEEN '{fromDate}' AND '{toDate}'
                    GROUP BY sd.Barcode, sd.ProductName
                    ORDER BY TotalQty DESC", conn);
                
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new Dictionary<string, object>
                    {
                        ["Barcode"] = reader["Barcode"],
                        ["ProductName"] = reader["ProductName"],
                        ["TotalQty"] = reader["TotalQty"],
                        ["TotalSales"] = reader["TotalSales"],
                        ["InvoiceCount"] = reader["InvoiceCount"]
                    });
                }
                return Ok(list);
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // العملاء
        // ═══════════════════════════════════════════════════════════
        [HttpGet("customers")]
        public IActionResult Customers()
        {
            try
            {
                var list = new List<Dictionary<string, object>>();
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();
                
                var cmd = new SqlCommand(@"
                    SELECT DISTINCT CustomerName, 
                           SUM(RemainingAmount) AS Balance,
                           COUNT(*) AS InvoiceCount
                    FROM Sales 
                    WHERE CustomerName IS NOT NULL AND CustomerName <> '' AND CustomerName <> N'زبون نقدي'
                    GROUP BY CustomerName
                    ORDER BY CustomerName", conn);
                
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new Dictionary<string, object>
                    {
                        ["CustomerName"] = reader["CustomerName"],
                        ["Balance"] = reader["Balance"],
                        ["InvoiceCount"] = reader["InvoiceCount"]
                    });
                }
                return Ok(list);
            }
            catch (Exception ex)
            {
                return Ok(new { error = ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // جلب قواعد البيانات
        // ═══════════════════════════════════════════════════════════
        [HttpPost("databases")]
        public IActionResult GetDatabases([FromBody] ConnectionSettings settings)
        {
            try
            {
                string connStr = settings.UseWindowsAuth
                    ? $"Server={settings.ServerName};Database=master;Trusted_Connection=True;TrustServerCertificate=True;"
                    : $"Server={settings.ServerName};Database=master;User Id={settings.UserName};Password={settings.Password};TrustServerCertificate=True;";

                var databases = new List<string>();
                using var conn = new SqlConnection(connStr);
                conn.Open();

                using var cmd = new SqlCommand("SELECT name FROM sys.databases WHERE database_id > 4 ORDER BY name", conn);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    databases.Add(reader["name"].ToString()!);
                }

                return Ok(new { success = true, databases });
            }
            catch (Exception ex)
            {
                return Ok(new { success = false, message = ex.Message, databases = new List<string>() });
            }
        }
    }
}
