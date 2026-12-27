SET NOCOUNT ON

IF OBJECT_ID('tempdb..#ProductSales') IS NOT NULL
    DROP TABLE #ProductSales

IF OBJECT_ID('tempdb..#Orders') IS NOT NULL
    DROP TABLE #Orders

DECLARE @From     DATETIME
      , @To       DATETIME
      , @MinTotal MONEY

SELECT @From     = MIN(h.OrderDate)
     , @To       = MAX(h.OrderDate)
     , @MinTotal = AVG(h.TotalDue)
FROM Sales.SalesOrderHeader AS h
WHERE h.SalesPersonID = 274
    AND h.OnlineOrderFlag = 0

CREATE TABLE #Orders
(
      SalesOrderID INT      NOT NULL PRIMARY KEY
    , CustomerID   INT      NOT NULL
    , TerritoryID  INT      NULL
    , OrderDate    DATETIME NOT NULL
    , TotalDue     MONEY    NOT NULL
)

INSERT INTO #Orders
(
      SalesOrderID
    , CustomerID
    , TerritoryID
    , OrderDate
    , TotalDue
)
SELECT h.SalesOrderID
     , h.CustomerID
     , h.TerritoryID
     , h.OrderDate
     , h.TotalDue
FROM Sales.SalesOrderHeader AS h WITH (NOLOCK)
WHERE h.OrderDate >= @From
    AND h.OrderDate < DATEADD(DAY, 1, @To)
    AND h.TotalDue >= @MinTotal

CREATE NONCLUSTERED INDEX IX_Orders_Territory ON #Orders (TerritoryID) INCLUDE (CustomerID, TotalDue)

DECLARE @Territories TABLE
(
      TerritoryID    INT          NOT NULL PRIMARY KEY
    , TerritoryGroup NVARCHAR(50) NOT NULL
    , TerritoryCode  VARCHAR(8)   NOT NULL
    , Orders         INT          NOT NULL
    , Customers      INT          NOT NULL
    , Total          MONEY        NOT NULL
)

INSERT INTO @Territories
(
      TerritoryID
    , TerritoryGroup
    , TerritoryCode
    , Orders
    , Customers
    , Total
)
SELECT TerritoryID
     , TerritoryGroup
     , TerritoryCode
     , Orders
     , Customers
     , Total
FROM (
    SELECT TerritoryID
         , TerritoryGroup
         , TerritoryCode
         , Orders
         , Customers
         , Total
         , ROW_NUMBER() OVER (PARTITION BY TerritoryGroup ORDER BY Total DESC) AS Place
    FROM (
        SELECT TerritoryID    = o.TerritoryID
             , TerritoryGroup = st.[Group]
             , TerritoryCode  = dbo.ufnLeadingZeros(o.TerritoryID)
             , Orders         = COUNT(*)
             , Customers      = COUNT(DISTINCT o.CustomerID)
             , Total          = SUM(o.TotalDue)
        FROM #Orders              AS o
        JOIN Sales.SalesTerritory AS st ON st.TerritoryID = o.TerritoryID
        GROUP BY o.TerritoryID
               , st.[Group]
    ) AS t
) AS t
WHERE Place > 2

CREATE TABLE #ProductSales
(
      ProductID      INT    NOT NULL
    , TerritoryID    INT    NOT NULL
    , Lines          BIGINT NOT NULL
    , Quantity       INT    NOT NULL
    , Revenue        MONEY  NOT NULL
    , Customers      BIGINT NOT NULL
    , RecentQuantity INT    NULL
    , ListPrice      MONEY  NULL
    , PRIMARY KEY (ProductID, TerritoryID)
)

INSERT INTO #ProductSales
(
      ProductID
    , TerritoryID
    , Lines
    , Quantity
    , Revenue
    , Customers
)
SELECT d.ProductID
     , h.TerritoryID
     , COUNT_BIG(*)
     , SUM(d.OrderQty)
     , SUM(d.LineTotal)
     , COUNT_BIG(DISTINCT h.CustomerID)
FROM Sales.SalesOrderDetail AS d
JOIN Sales.SalesOrderHeader AS h ON h.SalesOrderID = d.SalesOrderID
                                AND h.SalesOrderID = d.SalesOrderID
GROUP BY d.ProductID
       , h.TerritoryID

;WITH cte AS (
    SELECT *
    FROM #ProductSales
)
MERGE cte AS t
USING (
    SELECT d.ProductID      AS ProductID
         , o.TerritoryID    AS TerritoryID
         , SUM(d.OrderQty)  AS Quantity
         , SUM(d.LineTotal) AS Revenue
    FROM #Orders                AS o
    JOIN Sales.SalesOrderDetail AS d ON d.SalesOrderID = o.SalesOrderID
    WHERE o.TerritoryID IS NOT NULL
    GROUP BY d.ProductID
           , o.TerritoryID
) AS s ON s.ProductID = t.ProductID
      AND s.TerritoryID = t.TerritoryID
WHEN MATCHED THEN
    UPDATE SET RecentQuantity = s.Quantity
             , Revenue        = t.Revenue - 1
WHEN NOT MATCHED BY TARGET THEN
    INSERT (ProductID, TerritoryID, Lines, Quantity, Revenue, Customers, RecentQuantity)
    VALUES (s.ProductID, s.TerritoryID, 0, s.Quantity, s.Revenue, 0, s.Quantity)
WHEN NOT MATCHED BY SOURCE AND t.Lines < 5 THEN
    DELETE;

SELECT TOP (20) st.[Name]                      AS Territory
              , p.[Name]                       AS [Product]
              , COUNT(DISTINCT o.SalesOrderID) AS Orders
              , SUM(d.OrderQty)                AS Quantity
              , SUM(d.LineTotal)               AS Revenue
              , MAX(t.Total)                   AS TerritoryTotal
FROM #Orders                AS o
JOIN @Territories           AS t ON t.TerritoryID = o.TerritoryID
JOIN Sales.SalesTerritory   AS st ON st.TerritoryID = o.TerritoryID
JOIN Sales.SalesOrderDetail AS d ON d.SalesOrderID = o.SalesOrderID
JOIN Production.[Product]   AS p ON p.ProductID = d.ProductID
GROUP BY st.[Name]
       , p.[Name]
ORDER BY Revenue DESC

;WITH XMLNAMESPACES (DEFAULT 'http://schemas.microsoft.com/sqlserver/2004/07/adventure-works/StoreSurvey')
SELECT TOP (20) s.[Name]                                                                                                      AS Store
              , o.Orders
              , o.Ordered
              , x.d.value('(AnnualSales)[1]', 'MONEY')                                                                        AS AnnualSales
              , x.d.value('(YearOpened)[1]', 'INT')                                                                           AS YearOpened
              , x.d.value('(NumberEmployees)[1]', 'INT')                                                                      AS Employees
              , x.d.value('(Specialty)[1]', 'NVARCHAR(50)')                                                                   AS Specialty
              , u.Survey.value('(/StoreSurvey/AnnualRevenue)[1]', 'MONEY')                                                    AS AnnualRevenue
              , u.Survey.value('(/StoreSurvey/BankName)[1]', 'NVARCHAR(50)')                                                  AS BankName
              , u.Survey.value('(/StoreSurvey/BusinessType)[1]', 'nchar(5)')                                                  AS BusinessType
              , u.Survey.value('(/StoreSurvey/SquareFeet)[1]', 'INT')                                                         AS SquareFeet
              , u.Survey.value('(/StoreSurvey/Brands)[1]', 'NVARCHAR(10)')                                                    AS Brands
              , u.Survey.value('(/StoreSurvey/Internet)[1]', 'NVARCHAR(10)')                                                  AS Internet
              , u.Survey.value('count(/StoreSurvey/*)', 'INT')                                                                AS Answers
              , u.Survey.value('string-length((/StoreSurvey/BankName)[1])', 'INT')                                            AS BankNameLength
              , u.Survey.value('concat((/StoreSurvey/BusinessType)[1], " / ", (/StoreSurvey/Specialty)[1])', 'NVARCHAR(100)') AS Kind
              , u.Survey.value('local-name((/StoreSurvey/*)[last()])', 'NVARCHAR(50)')                                        AS LastAnswer
              , u.Survey.exist('/StoreSurvey[Specialty = "Mountain"]')                                                        AS Mountain
              , u.Survey.exist('/StoreSurvey[AnnualSales > 1000000]')                                                         AS Large
              , u.Survey.query('/StoreSurvey/Brands')                                                                         AS BrandsXml
              , f.Filled
FROM (
    SELECT c.StoreID
         , COUNT(*)        AS Orders
         , SUM(o.TotalDue) AS Ordered
    FROM #Orders        AS o
    JOIN Sales.Customer AS c ON c.CustomerID = o.CustomerID
    WHERE c.StoreID IS NOT NULL
    GROUP BY c.StoreID
) AS o
JOIN Sales.Store AS s ON s.BusinessEntityID = o.StoreID
CROSS APPLY s.Demographics.nodes('/StoreSurvey') AS x(d)
CROSS APPLY (SELECT CONVERT(XML, s.Demographics) AS Survey) AS u
OUTER APPLY (
    SELECT COUNT(*) AS Filled
    FROM u.Survey.nodes('/StoreSurvey/*') AS e(n)
    WHERE e.n.value('.', 'NVARCHAR(100)') <> ''
) AS f
ORDER BY o.Ordered DESC

SELECT TOP (20) x.[Product]
              , x.Carrier
              , x.Revenue
FROM (
    SELECT CAST(p.[Name] AS NVARCHAR(4000))                AS [Product]
         , CAST(d.CarrierTrackingNumber AS NVARCHAR(4000)) AS Carrier
         , d.LineTotal                                     AS Revenue
         , ROW_NUMBER() OVER (
               PARTITION BY CAST(p.[Name] AS NVARCHAR(4000))
               ORDER BY CAST(d.CarrierTrackingNumber AS NVARCHAR(4000)), d.LineTotal DESC
           )                                               AS Place
    FROM Sales.SalesOrderDetail AS d
    JOIN Production.[Product]   AS p ON p.ProductID = d.ProductID
) AS x
WHERE x.Place = 1
ORDER BY x.Revenue DESC

SELECT TOP (20) d.SalesOrderID
              , d.SalesOrderDetailID
              , d.ProductID
              , d.LineTotal
FROM Sales.SalesOrderDetail AS d
ORDER BY dbo.ufnLeadingZeros(d.ProductID)
       , d.LineTotal DESC

UPDATE ps
SET ListPrice = p.ListPrice
  , ProductID = p.ProductID
FROM #ProductSales        AS ps
JOIN Production.[Product] AS p ON p.ProductID = ps.ProductID

INSERT INTO #ProductSales
(
      ProductID
    , TerritoryID
    , Lines
    , Quantity
    , Revenue
    , Customers
    , ListPrice
)
SELECT ps.ProductID
     , 0
     , 0
     , ps.Quantity
     , ps.Revenue
     , 0
     , ps.ListPrice
FROM #ProductSales AS ps
WHERE ps.TerritoryID = 1