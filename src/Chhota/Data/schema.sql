-- Safe to run repeatedly. Applied at startup by SqlSchema.

IF NOT EXISTS (SELECT 1 FROM sys.sequences WHERE name = 'UrlSeq')
    CREATE SEQUENCE dbo.UrlSeq AS BIGINT START WITH 1 INCREMENT BY 1 CACHE 1000;

IF OBJECT_ID('dbo.Urls') IS NULL
    CREATE TABLE dbo.Urls
    (
        Id        BIGINT         NOT NULL CONSTRAINT PK_Urls PRIMARY KEY,
        -- Binary collation: codes are case-sensitive, the server default usually is not.
        Code      VARCHAR(20)    COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT UQ_Urls_Code UNIQUE,
        LongUrl   NVARCHAR(2048) NOT NULL,
        CreatedAt DATETIMEOFFSET NOT NULL,
        ExpiresAt DATETIMEOFFSET NULL
    );

IF OBJECT_ID('dbo.Clicks') IS NULL
BEGIN
    CREATE TABLE dbo.Clicks
    (
        Id        BIGINT IDENTITY NOT NULL CONSTRAINT PK_Clicks PRIMARY KEY,
        UrlId     BIGINT          NOT NULL CONSTRAINT FK_Clicks_Urls REFERENCES dbo.Urls (Id),
        ClickedAt DATETIMEOFFSET  NOT NULL,
        Referrer  NVARCHAR(255)   NULL
    );
    CREATE INDEX IX_Clicks_Url_Time ON dbo.Clicks (UrlId, ClickedAt) INCLUDE (Referrer);
END;
