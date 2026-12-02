-- A SQLite database made by the code of the tag v1.0.0-kodehode: its own migrations, demo data and meeting service.
-- All content is made up. Do not edit: the file is the evidence of what version 1 stored. See docs/TESTING.md.
PRAGMA foreign_keys = OFF;
BEGIN;
CREATE TABLE "__EFMigrationsLock" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK___EFMigrationsLock" PRIMARY KEY,
    "Timestamp" TEXT NOT NULL
);
CREATE TABLE "__EFMigrationsHistory" (
    "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
    "ProductVersion" TEXT NOT NULL
);
CREATE TABLE "HousingUnits" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_HousingUnits" PRIMARY KEY AUTOINCREMENT,
    "Address" TEXT NOT NULL
, "AreaSquareMeters" TEXT NULL, "HousingType" TEXT NULL, "IsActive" INTEGER NOT NULL DEFAULT 1, "Notes" TEXT NULL, "OwnerEmail" TEXT NULL, "OwnerName" TEXT NULL, "OwnerPhoneNumber" TEXT NULL, "SecondOwnerEmail" TEXT NULL, "SecondOwnerName" TEXT NULL, "SecondOwnerPhoneNumber" TEXT NULL, "SectionNumber" INTEGER NULL, "UnitNumber" TEXT NULL);
CREATE TABLE "BoardCases" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_BoardCases" PRIMARY KEY AUTOINCREMENT,
    "Title" TEXT NOT NULL,
    "Description" TEXT NULL,
    "Status" TEXT NOT NULL,
    "Priority" TEXT NOT NULL,
    "CreatedAt" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL,
    "MeetingDate" TEXT NULL,
    "Decision" TEXT NULL,
    "HousingUnitId" INTEGER NULL,
    "Notes" TEXT NULL, "DecisionDate" TEXT NULL,
    CONSTRAINT "FK_BoardCases_HousingUnits_HousingUnitId" FOREIGN KEY ("HousingUnitId") REFERENCES "HousingUnits" ("Id") ON DELETE RESTRICT
);
CREATE TABLE "TaskItems" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_TaskItems" PRIMARY KEY AUTOINCREMENT,
    "Title" TEXT NOT NULL,
    "Description" TEXT NULL,
    "Category" TEXT NOT NULL,
    "Status" TEXT NOT NULL,
    "Priority" TEXT NOT NULL,
    "DueDate" TEXT NULL,
    "AssignedTo" TEXT NULL,
    "HousingUnitId" INTEGER NULL,
    "BoardCaseId" INTEGER NULL,
    "CreatedAt" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL,
    "CompletedAt" TEXT NULL,
    "Notes" TEXT NULL,
    CONSTRAINT "FK_TaskItems_BoardCases_BoardCaseId" FOREIGN KEY ("BoardCaseId") REFERENCES "BoardCases" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_TaskItems_HousingUnits_HousingUnitId" FOREIGN KEY ("HousingUnitId") REFERENCES "HousingUnits" ("Id") ON DELETE RESTRICT
);
CREATE TABLE "ChargingFacilities" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_ChargingFacilities" PRIMARY KEY AUTOINCREMENT,
    "Name" TEXT NOT NULL,
    "Notes" TEXT NULL,
    "CreatedAt" TEXT NOT NULL,
    CONSTRAINT "CK_ChargingFacilities_OneFacility" CHECK ("Id" = 1)
);
CREATE TABLE "EvChargers" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_EvChargers" PRIMARY KEY AUTOINCREMENT,
    "ChargingFacilityId" INTEGER NOT NULL,
    "HousingUnitId" INTEGER NOT NULL,
    "ChargerNumber" TEXT NULL,
    "Manufacturer" TEXT NULL,
    "Model" TEXT NULL,
    "Status" TEXT NOT NULL,
    "HasElectricVehicle" INTEGER NULL,
    "Notes" TEXT NULL,
    "CreatedAt" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL,
    CONSTRAINT "FK_EvChargers_ChargingFacilities_ChargingFacilityId" FOREIGN KEY ("ChargingFacilityId") REFERENCES "ChargingFacilities" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_EvChargers_HousingUnits_HousingUnitId" FOREIGN KEY ("HousingUnitId") REFERENCES "HousingUnits" ("Id") ON DELETE RESTRICT
);
CREATE TABLE "Meters" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Meters" PRIMARY KEY AUTOINCREMENT,
    "CabinetNumber" INTEGER NULL,
    "ChargingFacilityId" INTEGER NOT NULL,
    "Kind" TEXT NOT NULL,
    "EvChargerId" INTEGER NULL,
    "Name" TEXT NOT NULL,
    "Notes" TEXT NULL,
    "CreatedAt" TEXT NOT NULL,
    CONSTRAINT "CK_Meters_KindFields" CHECK (("Kind" = 'Main' AND "EvChargerId" IS NULL AND "CabinetNumber" IS NULL) OR ("Kind" = 'Sub' AND "EvChargerId" IS NOT NULL AND "CabinetNumber" IS NOT NULL AND "CabinetNumber" IN (1, 2))),
    CONSTRAINT "FK_Meters_ChargingFacilities_ChargingFacilityId" FOREIGN KEY ("ChargingFacilityId") REFERENCES "ChargingFacilities" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_Meters_EvChargers_EvChargerId" FOREIGN KEY ("EvChargerId") REFERENCES "EvChargers" ("Id") ON DELETE RESTRICT
);
CREATE TABLE "MeterReadings" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_MeterReadings" PRIMARY KEY AUTOINCREMENT,
    "MeterId" INTEGER NOT NULL,
    "ReadAt" TEXT NOT NULL,
    "Kwh" TEXT NOT NULL,
    "RegisteredAt" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL,
    "Notes" TEXT NULL,
    CONSTRAINT "CK_MeterReadings_NonNegativeKwh" CHECK (CAST("Kwh" AS REAL) >= 0),
    CONSTRAINT "FK_MeterReadings_Meters_MeterId" FOREIGN KEY ("MeterId") REFERENCES "Meters" ("Id") ON DELETE RESTRICT
);
CREATE TABLE "Meetings" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Meetings" PRIMARY KEY AUTOINCREMENT,
    "Type" TEXT NOT NULL,
    "Title" TEXT NOT NULL,
    "Date" TEXT NOT NULL,
    "StartTime" TEXT NULL,
    "Location" TEXT NULL,
    "Status" TEXT NOT NULL,
    "Minutes" TEXT NULL,
    "CreatedAt" TEXT NOT NULL,
    "UpdatedAt" TEXT NOT NULL
);
CREATE TABLE "AgendaItems" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_AgendaItems" PRIMARY KEY AUTOINCREMENT,
    "MeetingId" INTEGER NOT NULL,
    "Position" INTEGER NOT NULL,
    "Title" TEXT NOT NULL,
    "Description" TEXT NULL,
    "Status" TEXT NOT NULL,
    "Minutes" TEXT NULL,
    "BoardCaseId" INTEGER NULL,
    CONSTRAINT "FK_AgendaItems_BoardCases_BoardCaseId" FOREIGN KEY ("BoardCaseId") REFERENCES "BoardCases" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_AgendaItems_Meetings_MeetingId" FOREIGN KEY ("MeetingId") REFERENCES "Meetings" ("Id") ON DELETE RESTRICT
);
CREATE TABLE "MeetingAttendees" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_MeetingAttendees" PRIMARY KEY AUTOINCREMENT,
    "MeetingId" INTEGER NOT NULL,
    "Name" TEXT NOT NULL,
    "Role" TEXT NULL,
    "Attendance" TEXT NOT NULL,
    "HasVotingRight" INTEGER NOT NULL,
    CONSTRAINT "FK_MeetingAttendees_Meetings_MeetingId" FOREIGN KEY ("MeetingId") REFERENCES "Meetings" ("Id") ON DELETE RESTRICT
);
CREATE TABLE "MeetingMinutesVersions" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_MeetingMinutesVersions" PRIMARY KEY AUTOINCREMENT,
    "MeetingId" INTEGER NOT NULL,
    "VersionNumber" INTEGER NOT NULL,
    "ApprovedAt" TEXT NOT NULL,
    "Content" TEXT NOT NULL,
    CONSTRAINT "FK_MeetingMinutesVersions_Meetings_MeetingId" FOREIGN KEY ("MeetingId") REFERENCES "Meetings" ("Id") ON DELETE RESTRICT
);
CREATE TABLE "MeetingDecisions" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_MeetingDecisions" PRIMARY KEY AUTOINCREMENT,
    "AgendaItemId" INTEGER NOT NULL,
    "Proposal" TEXT NOT NULL,
    "Result" TEXT NOT NULL,
    "VotesFor" INTEGER NULL,
    "VotesAgainst" INTEGER NULL,
    "VotesAbstained" INTEGER NULL,
    "BoardCaseId" INTEGER NULL,
    CONSTRAINT "FK_MeetingDecisions_AgendaItems_AgendaItemId" FOREIGN KEY ("AgendaItemId") REFERENCES "AgendaItems" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_MeetingDecisions_BoardCases_BoardCaseId" FOREIGN KEY ("BoardCaseId") REFERENCES "BoardCases" ("Id") ON DELETE RESTRICT
);
CREATE TABLE "DecisionFollowUps" (
    "MeetingDecisionId" INTEGER NOT NULL,
    "TaskItemId" INTEGER NOT NULL,
    CONSTRAINT "PK_DecisionFollowUps" PRIMARY KEY ("MeetingDecisionId", "TaskItemId"),
    CONSTRAINT "FK_DecisionFollowUps_MeetingDecisions_MeetingDecisionId" FOREIGN KEY ("MeetingDecisionId") REFERENCES "MeetingDecisions" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_DecisionFollowUps_TaskItems_TaskItemId" FOREIGN KEY ("TaskItemId") REFERENCES "TaskItems" ("Id") ON DELETE CASCADE
);
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261117121842_InitialCreate', '10.0.15');
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261117130611_AddHousingUnitDetails', '10.0.15');
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261118120607_AddBoardCases', '10.0.15');
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261118130406_AddBoardCaseDecisionDate', '10.0.15');
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261119083132_AddTaskItems', '10.0.15');
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261120091703_AddChargingFacility', '10.0.15');
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261201111216_AddMeetings', '10.0.15');
INSERT INTO "HousingUnits" ("Id", "Address", "AreaSquareMeters", "HousingType", "IsActive", "Notes", "OwnerEmail", "OwnerName", "OwnerPhoneNumber", "SecondOwnerEmail", "SecondOwnerName", "SecondOwnerPhoneNumber", "SectionNumber", "UnitNumber") VALUES (1, 'Fiktivdalen 10A', '118.5', 'Duplex', 1, 'Carport: én plass, nær inngangen. Fiktive demodata.', 'ola.eksempel@example.com', 'Ola Eksempel', '+47 000 00 101', 'kari.eksempel@example.com', 'Kari Eksempel', NULL, 1, '10A');
INSERT INTO "HousingUnits" ("Id", "Address", "AreaSquareMeters", "HousingType", "IsActive", "Notes", "OwnerEmail", "OwnerName", "OwnerPhoneNumber", "SecondOwnerEmail", "SecondOwnerName", "SecondOwnerPhoneNumber", "SectionNumber", "UnitNumber") VALUES (2, 'Fiktivdalen 10B', '112.0', 'Duplex', 1, 'Carport: én plass. Fiktive demodata.', 'per.testesen@example.com', 'Per Testesen', '+47 000 00 102', NULL, NULL, NULL, 2, '10B');
INSERT INTO "HousingUnits" ("Id", "Address", "AreaSquareMeters", "HousingType", "IsActive", "Notes", "OwnerEmail", "OwnerName", "OwnerPhoneNumber", "SecondOwnerEmail", "SecondOwnerName", "SecondOwnerPhoneNumber", "SectionNumber", "UnitNumber") VALUES (3, 'Fiktivdalen 12A', '127.0', 'Duplex', 1, 'Carport: én plass med utebod. Fiktive demodata.', 'lise.prove@example.com', 'Lise Prøve', NULL, NULL, 'Tor Prøve', NULL, 3, '12A');
INSERT INTO "HousingUnits" ("Id", "Address", "AreaSquareMeters", "HousingType", "IsActive", "Notes", "OwnerEmail", "OwnerName", "OwnerPhoneNumber", "SecondOwnerEmail", "SecondOwnerName", "SecondOwnerPhoneNumber", "SectionNumber", "UnitNumber") VALUES (4, 'Fiktivdalen 12B', '95.0', 'Duplex', 1, 'Carport: én plass. Fiktive demodata.', NULL, 'Nils Demo', NULL, NULL, NULL, NULL, 4, '12B');
INSERT INTO "HousingUnits" ("Id", "Address", "AreaSquareMeters", "HousingType", "IsActive", "Notes", "OwnerEmail", "OwnerName", "OwnerPhoneNumber", "SecondOwnerEmail", "SecondOwnerName", "SecondOwnerPhoneNumber", "SectionNumber", "UnitNumber") VALUES (5, 'Fiktivdalen 14A', '139.0', 'Duplex', 1, 'Carport: én plass. Fiktive demodata.', NULL, 'Anna Demo', '+47 000 00 105', NULL, 'Jon Demo', '+47 000 00 205', 5, '14A');
INSERT INTO "HousingUnits" ("Id", "Address", "AreaSquareMeters", "HousingType", "IsActive", "Notes", "OwnerEmail", "OwnerName", "OwnerPhoneNumber", "SecondOwnerEmail", "SecondOwnerName", "SecondOwnerPhoneNumber", "SectionNumber", "UnitNumber") VALUES (6, 'Fiktivdalen 14B', '105.0', 'Duplex', 1, 'Carport: én plass. Fiktive demodata.', 'eva.fiktiv@example.com', 'Eva Fiktiv', NULL, NULL, NULL, NULL, 6, '14B');
INSERT INTO "HousingUnits" ("Id", "Address", "AreaSquareMeters", "HousingType", "IsActive", "Notes", "OwnerEmail", "OwnerName", "OwnerPhoneNumber", "SecondOwnerEmail", "SecondOwnerName", "SecondOwnerPhoneNumber", "SectionNumber", "UnitNumber") VALUES (7, 'Fiktivdalen 16A', '145.0', 'Duplex', 1, 'Carport: én plass, største i sameiet. Fiktive demodata.', 'mari.fiktiv@example.com', 'Mari Fiktiv', '+47 000 00 107', 'svein.fiktiv@example.com', 'Svein Fiktiv', '+47 000 00 207', 7, '16A');
INSERT INTO "HousingUnits" ("Id", "Address", "AreaSquareMeters", "HousingType", "IsActive", "Notes", "OwnerEmail", "OwnerName", "OwnerPhoneNumber", "SecondOwnerEmail", "SecondOwnerName", "SecondOwnerPhoneNumber", "SectionNumber", "UnitNumber") VALUES (8, 'Fiktivdalen 16B', '101.5', 'Duplex', 1, 'Carport: én plass. Fiktive demodata.', NULL, 'Hans Fiktiv', '+47 000 00 108', NULL, NULL, NULL, 8, '16B');
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (1, 'Vedlikehold av felles uteområde', 'Plen, hekker og beplantning i fellesarealene trenger fast stell gjennom sesongen.', 'Decided', 'Normal', '2026-09-04 10:30:00', '2026-09-19 10:30:00', '2026-09-19', 'Vedtatt å leie inn gartner to ganger i sesongen, innenfor budsjettert ramme.', NULL, 'Se tilbud fra gartner i saksmappen (fiktiv).', '2026-09-19');
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (2, 'Service på elbilladeanlegget', 'Ladeanlegget har ikke vært kontrollert siden installasjonen. Én lader er midlertidig deaktivert.', 'InProgress', 'High', '2026-10-19 10:30:00', '2026-10-25 10:30:00', '2026-11-27', NULL, NULL, 'Innhent tilbud på årlig serviceavtale. Se også gjennomgang av kapasitet.', NULL);
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (3, 'Inspeksjon av carporter', 'Årlig kontroll av tak, stolper og takrenner på alle åtte carportene.', 'Decided', 'Normal', '2026-09-29 10:30:00', '2026-10-14 10:30:00', '2026-10-14', 'Vedtatt at nestleder gjennomfører befaring, og at funn rapporteres til styret.', NULL, NULL, '2026-10-14');
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (4, 'Utskifting av fellesbelysning', 'Flere av lampene langs gangveiene er defekte, og eksisterende armaturer bruker mye strøm.', 'InProgress', 'High', '2026-10-09 10:30:00', '2026-10-13 10:30:00', '2026-11-13', NULL, NULL, 'Styret ønsker LED og sensorstyring. Pristilbud mangler fortsatt.', NULL);
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (5, 'Forberedelse til årlig sameiemøte', 'Innkalling, saksliste og årsberetning må være klar i god tid før møtet.', 'New', 'High', '2026-11-15 10:30:00', '2026-11-15 10:30:00', '2026-12-09', NULL, NULL, NULL, NULL);
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (6, 'Reparasjon av felles gjerde', 'Gjerdet mot veien var skadet etter en storm.', 'Closed', 'Normal', '2026-07-31 10:30:00', '2026-08-30 10:30:00', '2026-08-15', 'Vedtatt å reparere gjerdet og male stolpene. Arbeidet er utført.', NULL, 'Saken er ferdigbehandlet.', '2026-08-15');
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (7, 'Snørydding og vintervedlikehold', 'Avtale om brøyting av felles vei og parkering, og strøing av gangveier.', 'Decided', 'Normal', '2026-10-29 10:30:00', '2026-11-08 10:30:00', '2026-11-08', 'Vedtatt å inngå sesongavtale om brøyting. Strøing gjøres på dugnad.', NULL, NULL, '2026-11-08');
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (8, 'Kontroll av drenering', 'Vann blir stående ved enkelte nedløp etter kraftig regn. Dreneringen bør kontrolleres.', 'New', 'Normal', '2026-11-10 10:30:00', '2026-11-10 10:30:00', '2026-12-18', NULL, NULL, NULL, NULL);
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (9, 'Oppmerking av gjesteparkering', 'Gjesteparkeringen mangler tydelig oppmerking, og plassene brukes tilfeldig.', 'Closed', 'Low', '2026-08-20 10:30:00', '2026-09-09 10:30:00', '2026-08-30', 'Vedtatt å merke fire gjesteplasser. Utført.', NULL, NULL, NULL);
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (10, 'Oppdatering av felles vedlikeholdsplan', 'Planen for kommende år bør oppdateres med nye behov og erfaringer.', 'InProgress', 'Low', '2026-11-04 10:30:00', '2026-11-08 10:30:00', '2027-01-02', NULL, NULL, 'Utkast deles med eierne før sameiemøtet.', NULL);
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (11, 'Henvendelse om lekkasje ved Fiktivdalen 12B', 'Eier melder om fuktskader i vegg mot carporten etter regnvær.', 'InProgress', 'High', '2026-11-14 10:30:00', '2026-11-15 10:30:00', '2026-11-24', NULL, 4, 'Eier har sendt bilder (fiktive). Rørlegger kontaktes.', NULL);
INSERT INTO "BoardCases" ("Id", "Title", "Description", "Status", "Priority", "CreatedAt", "UpdatedAt", "MeetingDate", "Decision", "HousingUnitId", "Notes", "DecisionDate") VALUES (12, 'Gjennomgang av ladeanleggets kapasitet', 'Flere ønsker å skaffe elbil. Er hovedsikringen og fordelingen dimensjonert for åtte ladere i bruk samtidig?', 'New', 'Normal', '2026-11-12 10:30:00', '2026-11-12 10:30:00', '2026-12-04', NULL, NULL, NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (1, 'Innhente pristilbud på LED-fellesbelysning', 'Minst to tilbud, med pris for armaturer og montering.', 'Maintenance', 'InProgress', 'High', '2026-11-15', 'Lise Prøve', NULL, 4, '2026-10-14 10:30:00', '2026-10-29 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (2, 'Bestille servicebesøk for elbilladerne', NULL, 'Maintenance', 'NotStarted', 'High', '2026-11-22', 'Ola Eksempel', NULL, 2, '2026-10-24 10:30:00', '2026-10-24 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (3, 'Kontrollere ladepunktet ved Fiktivdalen 14A', 'Laderen er midlertidig deaktivert. Finn årsaken sammen med elektriker.', 'Maintenance', 'InProgress', 'High', '2026-11-18', 'Svein Fiktiv', 5, 2, '2026-10-29 10:30:00', '2026-11-12 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (4, 'Sende innkalling til årlig sameiemøte', NULL, 'General', 'NotStarted', 'High', '2026-11-25', 'Ola Eksempel', NULL, 5, '2026-11-16 10:30:00', '2026-11-16 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (5, 'Samle nøkkeltall og saker til årsberetningen', NULL, 'General', 'NotStarted', 'Normal', '2026-12-06', 'Lise Prøve', NULL, 5, '2026-11-16 10:30:00', '2026-11-16 10:30:00', NULL, 'Hent vedtak fra styresakene.');
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (6, 'Befaring av drenering ved Fiktivdalen 10B', NULL, 'Maintenance', 'NotStarted', 'Normal', '2026-11-18', NULL, 2, 8, '2026-11-11 10:30:00', '2026-11-11 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (7, 'Tømme sluk og takrenner før frost', NULL, 'Maintenance', 'NotStarted', 'Normal', '2026-11-10', NULL, NULL, NULL, '2026-10-19 10:30:00', '2026-10-19 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (8, 'Rydde opp i lageret for strøgrus', NULL, 'Maintenance', 'NotStarted', 'Low', NULL, NULL, NULL, NULL, '2026-11-03 10:30:00', '2026-11-03 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (9, 'Bestille vinterbrøyting', NULL, 'Maintenance', 'Completed', 'High', '2026-11-04', 'Svein Fiktiv', NULL, 7, '2026-10-27 10:30:00', '2026-11-06 10:30:00', '2026-11-06 10:30:00', NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (10, 'Inspisere tak og takrenner på carportene', NULL, 'Maintenance', 'Completed', 'Normal', '2026-10-19', 'Nils Demo', NULL, 3, '2026-09-27 10:30:00', '2026-10-15 10:30:00', '2026-10-15 10:30:00', 'Ingen alvorlige funn. Mindre rust på to takrenner.');
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (11, 'Male gjerdestolper', NULL, 'Maintenance', 'Completed', 'Normal', '2026-08-20', 'Ola Eksempel', NULL, 6, '2026-08-02 10:30:00', '2026-08-18 10:30:00', '2026-08-18 10:30:00', NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (12, 'Merke gjesteparkeringsplassene', NULL, 'General', 'Completed', 'Low', '2026-08-28', 'Lise Prøve', NULL, 9, '2026-08-22 10:30:00', '2026-08-26 10:30:00', '2026-08-26 10:30:00', NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (13, 'Midlertidig tetting av lekkasje ved Fiktivdalen 12B', NULL, 'Maintenance', 'InProgress', 'High', '2026-11-19', 'Rørlegger (fiktiv)', 4, 11, '2026-11-14 10:30:00', '2026-11-16 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (14, 'Dokumentere fuktskade ved Fiktivdalen 12B', 'Ta bilder og notér målinger til forsikring og rørlegger.', 'General', 'InProgress', 'High', '2026-11-17', 'Nils Demo', 4, NULL, '2026-11-15 10:30:00', '2026-11-16 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (15, 'Oppdatere kontaktlisten for styret', NULL, 'General', 'NotStarted', 'Normal', '2026-12-23', 'Lise Prøve', NULL, NULL, '2026-11-08 10:30:00', '2026-11-08 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (16, 'Gå gjennom vedlikeholdsplanen for neste år', NULL, 'Maintenance', 'NotStarted', 'Low', '2027-01-12', 'Ola Eksempel', NULL, 10, '2026-11-06 10:30:00', '2026-11-06 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (17, 'Måle belastning på hovedsikringen med ladere i bruk', NULL, 'Maintenance', 'NotStarted', 'Normal', '2026-12-28', NULL, NULL, 12, '2026-11-13 10:30:00', '2026-11-13 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (18, 'Montere ny belysning ved carportene', NULL, 'Maintenance', 'NotStarted', 'Normal', NULL, NULL, NULL, 4, '2026-10-19 10:30:00', '2026-10-19 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (19, 'Rydde fellesområdet etter dugnad', NULL, 'General', 'Completed', 'Low', '2026-10-29', 'Dugnadsgruppen', NULL, NULL, '2026-10-19 10:30:00', '2026-10-28 10:30:00', '2026-10-28 10:30:00', NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (20, 'Fornye merking av postkasser ved Fiktivdalen 16A', NULL, 'General', 'NotStarted', 'Low', '2026-11-16', NULL, 7, NULL, '2026-11-09 10:30:00', '2026-11-09 10:30:00', NULL, NULL);
INSERT INTO "TaskItems" ("Id", "Title", "Description", "Category", "Status", "Priority", "DueDate", "AssignedTo", "HousingUnitId", "BoardCaseId", "CreatedAt", "UpdatedAt", "CompletedAt", "Notes") VALUES (21, 'Kjøp maling til det fiktive gjerdet', NULL, 'General', 'NotStarted', 'Normal', NULL, NULL, NULL, 2, '2026-11-18 10:30:00', '2026-11-18 10:30:00', NULL, NULL);
INSERT INTO "ChargingFacilities" ("Id", "Name", "Notes", "CreatedAt") VALUES (1, 'Fiktivdalen ladeanlegg', NULL, '2026-07-22 10:30:00');
INSERT INTO "EvChargers" ("Id", "ChargingFacilityId", "HousingUnitId", "ChargerNumber", "Manufacturer", "Model", "Status", "HasElectricVehicle", "Notes", "CreatedAt", "UpdatedAt") VALUES (1, 1, 1, 'L10A', 'Fiktiv Ladeteknikk AS', 'FL-7', 'InUse', 1, 'Fiktive demodata.', '2026-07-23 10:30:00', '2026-07-23 10:30:00');
INSERT INTO "EvChargers" ("Id", "ChargingFacilityId", "HousingUnitId", "ChargerNumber", "Manufacturer", "Model", "Status", "HasElectricVehicle", "Notes", "CreatedAt", "UpdatedAt") VALUES (2, 1, 2, 'L10B', 'Fiktiv Ladeteknikk AS', 'FL-7', 'NotInUse', 0, 'Fiktive demodata.', '2026-07-23 10:30:00', '2026-07-23 10:30:00');
INSERT INTO "EvChargers" ("Id", "ChargingFacilityId", "HousingUnitId", "ChargerNumber", "Manufacturer", "Model", "Status", "HasElectricVehicle", "Notes", "CreatedAt", "UpdatedAt") VALUES (3, 1, 3, 'L12A', 'Fiktiv Ladeteknikk AS', 'FL-11', 'InUse', 1, 'Fiktive demodata.', '2026-07-23 10:30:00', '2026-07-23 10:30:00');
INSERT INTO "EvChargers" ("Id", "ChargingFacilityId", "HousingUnitId", "ChargerNumber", "Manufacturer", "Model", "Status", "HasElectricVehicle", "Notes", "CreatedAt", "UpdatedAt") VALUES (4, 1, 4, 'L12B', 'Fiktiv Ladeteknikk AS', 'FL-7', 'NotInUse', 0, 'Fiktive demodata.', '2026-07-23 10:30:00', '2026-07-23 10:30:00');
INSERT INTO "EvChargers" ("Id", "ChargingFacilityId", "HousingUnitId", "ChargerNumber", "Manufacturer", "Model", "Status", "HasElectricVehicle", "Notes", "CreatedAt", "UpdatedAt") VALUES (5, 1, 5, 'L14A', 'Fiktiv Ladeteknikk AS', 'FL-7', 'TemporarilyDisabled', 1, 'Fiktive demodata.', '2026-07-23 10:30:00', '2026-10-27 10:30:00');
INSERT INTO "EvChargers" ("Id", "ChargingFacilityId", "HousingUnitId", "ChargerNumber", "Manufacturer", "Model", "Status", "HasElectricVehicle", "Notes", "CreatedAt", "UpdatedAt") VALUES (6, 1, 6, 'L14B', 'Fiktiv Ladeteknikk AS', 'FL-7', 'NotInUse', 0, 'Fiktive demodata.', '2026-07-23 10:30:00', '2026-07-23 10:30:00');
INSERT INTO "EvChargers" ("Id", "ChargingFacilityId", "HousingUnitId", "ChargerNumber", "Manufacturer", "Model", "Status", "HasElectricVehicle", "Notes", "CreatedAt", "UpdatedAt") VALUES (7, 1, 7, 'L16A', 'Fiktiv Ladeteknikk AS', 'FL-11', 'InUse', 1, 'Fiktive demodata.', '2026-07-23 10:30:00', '2026-07-23 10:30:00');
INSERT INTO "EvChargers" ("Id", "ChargingFacilityId", "HousingUnitId", "ChargerNumber", "Manufacturer", "Model", "Status", "HasElectricVehicle", "Notes", "CreatedAt", "UpdatedAt") VALUES (8, 1, 8, 'L16B', 'Fiktiv Ladeteknikk AS', 'FL-7', 'InUse', 1, 'Fiktive demodata.', '2026-07-23 10:30:00', '2026-07-23 10:30:00');
INSERT INTO "Meters" ("Id", "CabinetNumber", "ChargingFacilityId", "Kind", "EvChargerId", "Name", "Notes", "CreatedAt") VALUES (1, NULL, 1, 'Main', NULL, 'Hovedmåler', NULL, '2026-07-22 10:30:00');
INSERT INTO "Meters" ("Id", "CabinetNumber", "ChargingFacilityId", "Kind", "EvChargerId", "Name", "Notes", "CreatedAt") VALUES (2, 1, 1, 'Sub', 1, 'Undermåler Fiktivdalen 10A', NULL, '2026-07-23 10:30:00');
INSERT INTO "Meters" ("Id", "CabinetNumber", "ChargingFacilityId", "Kind", "EvChargerId", "Name", "Notes", "CreatedAt") VALUES (3, 1, 1, 'Sub', 2, 'Undermåler Fiktivdalen 10B', NULL, '2026-07-23 10:30:00');
INSERT INTO "Meters" ("Id", "CabinetNumber", "ChargingFacilityId", "Kind", "EvChargerId", "Name", "Notes", "CreatedAt") VALUES (4, 1, 1, 'Sub', 3, 'Undermåler Fiktivdalen 12A', NULL, '2026-07-23 10:30:00');
INSERT INTO "Meters" ("Id", "CabinetNumber", "ChargingFacilityId", "Kind", "EvChargerId", "Name", "Notes", "CreatedAt") VALUES (5, 1, 1, 'Sub', 4, 'Undermåler Fiktivdalen 12B', NULL, '2026-07-23 10:30:00');
INSERT INTO "Meters" ("Id", "CabinetNumber", "ChargingFacilityId", "Kind", "EvChargerId", "Name", "Notes", "CreatedAt") VALUES (6, 2, 1, 'Sub', 5, 'Undermåler Fiktivdalen 14A', NULL, '2026-07-23 10:30:00');
INSERT INTO "Meters" ("Id", "CabinetNumber", "ChargingFacilityId", "Kind", "EvChargerId", "Name", "Notes", "CreatedAt") VALUES (7, 2, 1, 'Sub', 6, 'Undermåler Fiktivdalen 14B', NULL, '2026-07-23 10:30:00');
INSERT INTO "Meters" ("Id", "CabinetNumber", "ChargingFacilityId", "Kind", "EvChargerId", "Name", "Notes", "CreatedAt") VALUES (8, 2, 1, 'Sub', 7, 'Undermåler Fiktivdalen 16A', NULL, '2026-07-23 10:30:00');
INSERT INTO "Meters" ("Id", "CabinetNumber", "ChargingFacilityId", "Kind", "EvChargerId", "Name", "Notes", "CreatedAt") VALUES (9, 2, 1, 'Sub', 8, 'Undermåler Fiktivdalen 16B', NULL, '2026-07-23 10:30:00');
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (1, 1, '2026-07-31 06:00:00', '48210.0', '2026-07-31 06:30:00', '2026-07-31 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (2, 2, '2026-07-31 06:00:00', '5120.4', '2026-07-31 06:30:00', '2026-07-31 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (3, 3, '2026-07-31 06:00:00', '14.2', '2026-07-31 06:30:00', '2026-07-31 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (4, 4, '2026-07-31 06:00:00', '4380.0', '2026-07-31 06:30:00', '2026-07-31 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (5, 5, '2026-07-31 06:00:00', '0.0', '2026-07-31 06:30:00', '2026-07-31 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (6, 6, '2026-07-31 06:00:00', '3890.6', '2026-07-31 06:30:00', '2026-07-31 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (7, 7, '2026-07-31 06:00:00', '12.4', '2026-07-31 06:30:00', '2026-07-31 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (8, 8, '2026-07-31 06:00:00', '7210.3', '2026-07-31 06:30:00', '2026-07-31 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (9, 9, '2026-07-31 06:00:00', '2950.8', '2026-07-31 06:30:00', '2026-07-31 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (10, 1, '2026-08-30 06:00:00', '49309.0', '2026-08-30 06:30:00', '2026-08-30 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (11, 2, '2026-08-30 06:00:00', '5330.4', '2026-08-30 06:30:00', '2026-08-30 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (12, 3, '2026-08-30 06:00:00', '14.2', '2026-08-30 06:30:00', '2026-08-30 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (13, 4, '2026-08-30 06:00:00', '4570.0', '2026-08-30 06:30:00', '2026-08-30 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (14, 5, '2026-08-30 06:00:00', '0.0', '2026-08-30 06:30:00', '2026-08-30 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (15, 6, '2026-08-30 06:00:00', '4050.6', '2026-08-30 06:30:00', '2026-08-30 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (16, 9, '2026-08-30 06:00:00', '3130.8', '2026-08-30 06:30:00', '2026-08-30 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (17, 8, '2026-08-30 06:00:00', '7550.3', '2026-08-31 06:00:00', '2026-08-31 06:00:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (18, 1, '2026-09-29 06:00:00', '50463.0', '2026-09-29 06:30:00', '2026-09-29 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (19, 2, '2026-09-29 06:00:00', '5560.4', '2026-09-29 06:30:00', '2026-09-29 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (20, 3, '2026-09-29 06:00:00', '14.2', '2026-09-29 06:30:00', '2026-09-29 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (21, 4, '2026-09-29 06:00:00', '4775.0', '2026-09-29 06:30:00', '2026-09-29 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (22, 5, '2026-09-29 06:00:00', '0.0', '2026-09-29 06:30:00', '2026-09-29 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (23, 6, '2026-09-29 06:00:00', '4190.6', '2026-09-29 06:30:00', '2026-09-29 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (24, 7, '2026-09-29 06:00:00', '12.4', '2026-09-29 06:30:00', '2026-09-29 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (25, 8, '2026-09-29 06:00:00', '7915.3', '2026-09-29 06:30:00', '2026-09-29 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (26, 9, '2026-09-29 06:00:00', '3325.8', '2026-09-29 06:30:00', '2026-09-29 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (27, 1, '2026-10-24 06:00:00', '51713.0', '2026-10-24 06:30:00', '2026-10-24 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (28, 2, '2026-10-24 06:00:00', '5840.4', '2026-10-24 06:30:00', '2026-10-24 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (29, 3, '2026-10-24 06:00:00', '14.2', '2026-10-24 06:30:00', '2026-10-24 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (30, 4, '2026-10-24 06:00:00', '5020.0', '2026-10-24 06:30:00', '2026-10-24 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (31, 5, '2026-10-24 06:00:00', '0.0', '2026-10-24 06:30:00', '2026-10-24 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (32, 6, '2026-10-24 06:00:00', '4290.6', '2026-10-24 06:30:00', '2026-10-24 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (33, 7, '2026-10-24 06:00:00', '12.4', '2026-10-24 06:30:00', '2026-10-24 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (34, 8, '2026-10-24 06:00:00', '8305.3', '2026-10-24 06:30:00', '2026-10-24 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (35, 9, '2026-10-24 06:00:00', '3530.8', '2026-10-24 06:30:00', '2026-10-24 06:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (36, 1, '2026-11-14 07:00:00', '52793.0', '2026-11-14 07:30:00', '2026-11-14 07:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (37, 2, '2026-11-14 07:00:00', '6095.4', '2026-11-14 07:30:00', '2026-11-14 07:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (38, 3, '2026-11-14 07:00:00', '14.2', '2026-11-14 07:30:00', '2026-11-14 07:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (39, 4, '2026-11-14 07:00:00', '5250.0', '2026-11-14 07:30:00', '2026-11-14 07:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (40, 5, '2026-11-14 07:00:00', '0.0', '2026-11-14 07:30:00', '2026-11-14 07:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (41, 6, '2026-11-14 07:00:00', '4290.6', '2026-11-14 07:30:00', '2026-11-14 07:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (42, 7, '2026-11-14 07:00:00', '12.4', '2026-11-14 07:30:00', '2026-11-14 07:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (43, 8, '2026-11-14 07:00:00', '8675.3', '2026-11-14 07:30:00', '2026-11-14 07:30:00', NULL);
INSERT INTO "MeterReadings" ("Id", "MeterId", "ReadAt", "Kwh", "RegisteredAt", "UpdatedAt", "Notes") VALUES (44, 9, '2026-11-14 07:00:00', '3740.8', '2026-11-14 07:30:00', '2026-11-14 07:30:00', NULL);
INSERT INTO "Meetings" ("Id", "Type", "Title", "Date", "StartTime", "Location", "Status", "Minutes", "CreatedAt", "UpdatedAt") VALUES (1, 'BoardMeeting', 'Styremøte i Fiktivdalen', '2026-11-12', '18:30:00', 'Fellesrommet', 'Approved', 'Fiktivt referat.
Linje to med '' apostrof.', '2026-11-18 10:30:00', '2026-11-18 10:30:00');
INSERT INTO "Meetings" ("Id", "Type", "Title", "Date", "StartTime", "Location", "Status", "Minutes", "CreatedAt", "UpdatedAt") VALUES (2, 'OwnersMeeting', 'Årsmøte i Fiktivdalen', '2027-03-04', NULL, NULL, 'Planned', NULL, '2026-11-18 10:30:00', '2026-11-18 10:30:00');
INSERT INTO "AgendaItems" ("Id", "MeetingId", "Position", "Title", "Description", "Status", "Minutes", "BoardCaseId") VALUES (1, 1, 1, 'Fiktivt gjerde', NULL, 'NotHandled', NULL, 1);
INSERT INTO "AgendaItems" ("Id", "MeetingId", "Position", "Title", "Description", "Status", "Minutes", "BoardCaseId") VALUES (2, 1, 2, 'Eventuelt', NULL, 'NotHandled', NULL, NULL);
INSERT INTO "AgendaItems" ("Id", "MeetingId", "Position", "Title", "Description", "Status", "Minutes", "BoardCaseId") VALUES (3, 2, 1, 'Regnskap', NULL, 'NotHandled', NULL, NULL);
INSERT INTO "MeetingAttendees" ("Id", "MeetingId", "Name", "Role", "Attendance", "HasVotingRight") VALUES (1, 1, 'Fiktiv Deltaker', 'Leder', 'Present', 1);
INSERT INTO "MeetingMinutesVersions" ("Id", "MeetingId", "VersionNumber", "ApprovedAt", "Content") VALUES (1, 1, 1, '2026-11-18 10:30:00', '{"Type":1,"Title":"Styrem\u00F8te i Fiktivdalen","Date":"2026-11-12","StartTime":"18:30:00","Location":"Fellesrommet","Minutes":"Fiktivt referat.\nLinje to med \u0027 apostrof.","Attendees":[{"Name":"Fiktiv Deltaker","Role":"Leder","Attendance":2,"HasVotingRight":true}],"AgendaItems":[{"Title":"Fiktivt gjerde","Description":null,"Status":1,"Minutes":null,"BoardCaseTitle":"Vedlikehold av felles uteomr\u00E5de","Decisions":[{"Proposal":"Gjerdet males til v\u00E5ren.","Result":2,"VotesFor":3,"VotesAgainst":1,"VotesAbstained":0,"BoardCaseTitle":"Service p\u00E5 elbilladeanlegget"}]},{"Title":"Eventuelt","Description":null,"Status":1,"Minutes":null,"BoardCaseTitle":null,"Decisions":[]}]}');
INSERT INTO "MeetingDecisions" ("Id", "AgendaItemId", "Proposal", "Result", "VotesFor", "VotesAgainst", "VotesAbstained", "BoardCaseId") VALUES (1, 1, 'Gjerdet males til våren.', 'Adopted', 3, 1, 0, 2);
INSERT INTO "DecisionFollowUps" ("MeetingDecisionId", "TaskItemId") VALUES (1, 21);
DELETE FROM sqlite_sequence;
INSERT INTO sqlite_sequence (name, seq) VALUES ('AgendaItems', 3);
INSERT INTO sqlite_sequence (name, seq) VALUES ('BoardCases', 12);
INSERT INTO sqlite_sequence (name, seq) VALUES ('ChargingFacilities', 1);
INSERT INTO sqlite_sequence (name, seq) VALUES ('EvChargers', 8);
INSERT INTO sqlite_sequence (name, seq) VALUES ('HousingUnits', 8);
INSERT INTO sqlite_sequence (name, seq) VALUES ('MeetingAttendees', 1);
INSERT INTO sqlite_sequence (name, seq) VALUES ('MeetingDecisions', 1);
INSERT INTO sqlite_sequence (name, seq) VALUES ('MeetingMinutesVersions', 1);
INSERT INTO sqlite_sequence (name, seq) VALUES ('Meetings', 2);
INSERT INTO sqlite_sequence (name, seq) VALUES ('MeterReadings', 44);
INSERT INTO sqlite_sequence (name, seq) VALUES ('Meters', 9);
INSERT INTO sqlite_sequence (name, seq) VALUES ('TaskItems', 21);
CREATE INDEX "IX_BoardCases_HousingUnitId" ON "BoardCases" ("HousingUnitId");
CREATE INDEX "IX_TaskItems_BoardCaseId" ON "TaskItems" ("BoardCaseId");
CREATE INDEX "IX_TaskItems_HousingUnitId" ON "TaskItems" ("HousingUnitId");
CREATE INDEX "IX_EvChargers_ChargingFacilityId" ON "EvChargers" ("ChargingFacilityId");
CREATE UNIQUE INDEX "IX_EvChargers_HousingUnitId" ON "EvChargers" ("HousingUnitId");
CREATE UNIQUE INDEX "IX_MeterReadings_MeterId_ReadAt" ON "MeterReadings" ("MeterId", "ReadAt");
CREATE UNIQUE INDEX "IX_Meters_ChargingFacilityId" ON "Meters" ("ChargingFacilityId") WHERE "Kind" = 'Main';
CREATE UNIQUE INDEX "IX_Meters_EvChargerId" ON "Meters" ("EvChargerId");
CREATE INDEX "IX_AgendaItems_BoardCaseId" ON "AgendaItems" ("BoardCaseId");
CREATE INDEX "IX_AgendaItems_MeetingId" ON "AgendaItems" ("MeetingId");
CREATE UNIQUE INDEX "IX_DecisionFollowUps_TaskItemId" ON "DecisionFollowUps" ("TaskItemId");
CREATE INDEX "IX_MeetingAttendees_MeetingId" ON "MeetingAttendees" ("MeetingId");
CREATE INDEX "IX_MeetingDecisions_AgendaItemId" ON "MeetingDecisions" ("AgendaItemId");
CREATE INDEX "IX_MeetingDecisions_BoardCaseId" ON "MeetingDecisions" ("BoardCaseId");
CREATE UNIQUE INDEX "IX_MeetingMinutesVersions_MeetingId_VersionNumber" ON "MeetingMinutesVersions" ("MeetingId", "VersionNumber");
COMMIT;
