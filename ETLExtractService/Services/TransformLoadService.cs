using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ETLExtractService.Services
{
        public class TransformLoadService
        {
            private readonly IConfiguration _config;
            private readonly ILogger<TransformLoadService> _logger;

            public TransformLoadService(IConfiguration config, ILogger<TransformLoadService> logger)
            {
                _config = config;
                _logger = logger;
            }

            public async Task ExecuteAsync()
            {
                try
                {
                    var stagingConn = _config.GetConnectionString("StagingDB");
                    var dwConn = _config.GetConnectionString("DataWarehouse");

                    using var connection = new SqlConnection(dwConn);
                    await connection.OpenAsync();

                    await LoadDimProduct(connection);
                    await LoadDimCustomer(connection);
                    await LoadDimLocation(connection);
                    await LoadDimDate(connection);
                    await LoadFactSales(connection);

                    _logger.LogInformation("Transform y Load completado.");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error en Transform/Load");
                }
            }

        private async Task LoadFactSales(SqlConnection connection)
        {
            var query = @"
            INSERT INTO AnalisisVentasDW.dbo.FactSales
            (ProductID, CustomerID, DateID, LocationID, Quantity, TotalAmount)
            SELECT
                od.ProductID,
                o.CustomerID,
                CONVERT(INT, CONVERT(VARCHAR(8), o.OrderDate, 112)) AS DateID,
                l.LocationID,
                od.Quantity,
                od.TotalPrice
            FROM StagingDB.dbo.Stg_OrderDetails od
            INNER JOIN StagingDB.dbo.Stg_Orders o ON od.OrderID = o.OrderID
            INNER JOIN StagingDB.dbo.Stg_Customers c ON o.CustomerID = c.CustomerID
            INNER JOIN AnalisisVentasDW.dbo.DimLocation l 
                ON l.City = c.City AND l.Country = c.Country
            WHERE NOT EXISTS (
                SELECT 1 
                FROM AnalisisVentasDW.dbo.FactSales f
                WHERE 
                    f.ProductID = od.ProductID AND
                    f.CustomerID = o.CustomerID AND
                    f.DateID = CONVERT(INT, CONVERT(VARCHAR(8), o.OrderDate, 112))
            )";

            using var cmd = new SqlCommand(query, connection);
            cmd.CommandTimeout = 120;
            await cmd.ExecuteNonQueryAsync();
        }
        private async Task LoadDimDate(SqlConnection connection)
        {
            var query = @"
        INSERT INTO AnalisisVentasDW.dbo.DimDate (DateID, FullDate, Month, Year)
        SELECT DISTINCT
            CONVERT(INT, FORMAT(o.OrderDate, 'yyyyMMdd')) AS DateID,
            o.OrderDate,
            MONTH(o.OrderDate),
            YEAR(o.OrderDate)
        FROM StagingDB.dbo.Stg_Orders o
        WHERE o.OrderDate IS NOT NULL
        AND NOT EXISTS (
            SELECT 1 FROM AnalisisVentasDW.dbo.DimDate d
            WHERE d.DateID = CONVERT(INT, FORMAT(o.OrderDate, 'yyyyMMdd'))
        )";

            using var cmd = new SqlCommand(query, connection);
            await cmd.ExecuteNonQueryAsync();
        }

        private async Task LoadDimLocation(SqlConnection connection)
        {
            var query = @"
            INSERT INTO AnalisisVentasDW.dbo.DimLocation (LocationID, City, Country)
            SELECT DISTINCT
                ROW_NUMBER() OVER (ORDER BY c.City, c.Country) AS LocationID,
                TRIM(c.City),
                TRIM(c.Country)
            FROM StagingDB.dbo.Stg_Customers c
            WHERE c.City IS NOT NULL AND c.Country IS NOT NULL
            AND NOT EXISTS (
                SELECT 1 FROM AnalisisVentasDW.dbo.DimLocation d
                WHERE d.City = c.City AND d.Country = c.Country
            )";

            using var cmd = new SqlCommand(query, connection);
            await cmd.ExecuteNonQueryAsync();
        }
        private async Task LoadDimCustomer(SqlConnection connection)
        {
                    var query = @"
            INSERT INTO AnalisisVentasDW.dbo.DimCustomer 
            (CustomerID, FirstName, LastName, Email, Phone)
            SELECT DISTINCT
                c.CustomerID,
                TRIM(c.FirstName),
                TRIM(c.LastName),
                LOWER(c.Email),
                c.Phone
            FROM StagingDB.dbo.Stg_Customers c
            WHERE NOT EXISTS (
                SELECT 1 FROM AnalisisVentasDW.dbo.DimCustomer d
                WHERE d.CustomerID = c.CustomerID
            )";     

            using var cmd = new SqlCommand(query, connection);
            await cmd.ExecuteNonQueryAsync();
        }


        private async Task LoadDimProduct(SqlConnection connection)
        {
            var query = @"
            INSERT INTO AnalisisVentasDW.dbo.DimProduct (ProductID, ProductName, Category, Price)
            SELECT DISTINCT
                p.ProductID,
                TRIM(p.ProductName),
                UPPER(p.Category),
                p.Price
            FROM StagingDB.dbo.Stg_Products p
            WHERE NOT EXISTS (
                SELECT 1 
                FROM AnalisisVentasDW.dbo.DimProduct d
                WHERE d.ProductID = p.ProductID
            )";

            using var cmd = new SqlCommand(query, connection);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
