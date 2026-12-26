-- FleetTracker schema for SQL Server / LocalDB.
-- The API runs this at startup in development (see DatabaseSetup). Safe to re-run: tables that
-- exist are left alone. To set up another server by hand, run it on an empty database.

-- ---------------------------------------------------------------------------
-- Event store: append-only, the source of truth.
-- One stream per trip ("trip-{id}") or vehicle ("vehicle-{id}").
-- ---------------------------------------------------------------------------
IF OBJECT_ID('dbo.Events') IS NULL
CREATE TABLE dbo.Events
(
    Id        BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Events PRIMARY KEY,
    StreamId  NVARCHAR(255) NOT NULL,
    EventType NVARCHAR(255) NOT NULL,
    EventData NVARCHAR(MAX) NOT NULL,   -- JSON
    Version   INT           NOT NULL,   -- 1, 2, 3... within a stream
    Timestamp DATETIME2     NOT NULL CONSTRAINT DF_Events_Timestamp DEFAULT GETUTCDATE(),

    -- Two writers can never append the same version to a stream
    CONSTRAINT UQ_Events_Stream_Version UNIQUE (StreamId, Version)
);
GO

-- ---------------------------------------------------------------------------
-- Read models: written by ReadModelProjector from the events above, and can be rebuilt from them.
-- All dates are UTC.
-- ---------------------------------------------------------------------------
IF OBJECT_ID('dbo.LiveMapView') IS NULL
CREATE TABLE dbo.LiveMapView
(
    VehicleId     UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_LiveMapView PRIMARY KEY,
    VehicleName   NVARCHAR(100)    NOT NULL,
    LicensePlate  NVARCHAR(50)     NOT NULL,
    Latitude      FLOAT            NOT NULL,   -- (0, 0) until the first location update
    Longitude     FLOAT            NOT NULL,
    Speed         FLOAT            NULL,       -- km/h
    Heading       FLOAT            NULL,       -- degrees
    Status        NVARCHAR(50)     NOT NULL CONSTRAINT DF_LiveMapView_Status DEFAULT 'Idle',
    ActiveTripId  UNIQUEIDENTIFIER NULL,
    LastUpdateUtc DATETIME2        NOT NULL
);
GO

IF OBJECT_ID('dbo.TripStatusView') IS NULL
CREATE TABLE dbo.TripStatusView
(
    TripId           UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_TripStatusView PRIMARY KEY,
    VehicleId        UNIQUEIDENTIFIER NOT NULL,
    VehicleName      NVARCHAR(100)    NOT NULL,
    DriverName       NVARCHAR(200)    NOT NULL,
    Status           NVARCHAR(50)     NOT NULL,   -- InProgress, Completed
    StartedAt        DATETIME2        NOT NULL,
    EndedAt          DATETIME2        NULL,
    EstimatedArrival DATETIME2        NULL,       -- at the next stop
    DistanceTraveled FLOAT            NOT NULL CONSTRAINT DF_TripStatusView_Distance DEFAULT 0,   -- km
    CurrentSpeed     FLOAT            NULL,       -- km/h
    StopsTotal       INT              NOT NULL CONSTRAINT DF_TripStatusView_StopsTotal DEFAULT 0,
    StopsCompleted   INT              NOT NULL CONSTRAINT DF_TripStatusView_StopsCompleted DEFAULT 0,
    AlertsCount      INT              NOT NULL CONSTRAINT DF_TripStatusView_AlertsCount DEFAULT 0
);
GO

IF OBJECT_ID('dbo.TripStopsView') IS NULL
CREATE TABLE dbo.TripStopsView
(
    StopId           UNIQUEIDENTIFIER NOT NULL
        CONSTRAINT DF_TripStopsView_StopId DEFAULT NEWID()
        CONSTRAINT PK_TripStopsView PRIMARY KEY,
    TripId           UNIQUEIDENTIFIER NOT NULL
        CONSTRAINT FK_Stops_Trip REFERENCES dbo.TripStatusView (TripId),
    SequenceNumber   INT              NOT NULL,
    Name             NVARCHAR(200)    NOT NULL,
    Address          NVARCHAR(500)    NOT NULL,
    Latitude         FLOAT            NOT NULL,
    Longitude        FLOAT            NOT NULL,
    Status           NVARCHAR(50)     NOT NULL CONSTRAINT DF_TripStopsView_Status DEFAULT 'Pending',   -- Pending, Active, Completed
    EstimatedArrival DATETIME2        NULL,
    ActualArrival    DATETIME2        NULL
);
GO

IF OBJECT_ID('dbo.SafetyAlertsView') IS NULL
CREATE TABLE dbo.SafetyAlertsView
(
    AlertId        UNIQUEIDENTIFIER NOT NULL
        CONSTRAINT DF_SafetyAlertsView_AlertId DEFAULT NEWID()
        CONSTRAINT PK_SafetyAlertsView PRIMARY KEY,
    TripId         UNIQUEIDENTIFIER NOT NULL,
    VehicleId      UNIQUEIDENTIFIER NOT NULL,
    VehicleName    NVARCHAR(100)    NOT NULL,
    AlertType      NVARCHAR(50)     NOT NULL,
    Latitude       FLOAT            NOT NULL,
    Longitude      FLOAT            NOT NULL,
    DecelerationG  FLOAT            NULL,
    OccurredAt     DATETIME2        NOT NULL,
    IsAcknowledged BIT              NOT NULL CONSTRAINT DF_SafetyAlertsView_IsAcknowledged DEFAULT 0
);
GO
