-- =============================================================================
-- RaceDay — tạo toàn bộ schema + bảng (PostgreSQL)
-- Sinh tự động từ EF Core migrations của 9 DbContext (2026-12-31, nhánh dev sau khi gộp
--   feat/race-day-identity-photo): iam, audit, device, map, event, payment, finance, photo, race_monitoring
-- Cách sinh: dotnet ef migrations script cho từng DbContext → chạy lên DB trống → pg_dump --schema-only.
-- Migration mới nhất mỗi module:
--   iam   20261231021600_AddIdentityPhotos (bảng iam.identity_photos: ảnh CCCD / hộ chiếu)
--         20261218083622_ProtectTicketClaimAccounts (iam.users.created_from_ticket_claim)
--   event 20261230214500_AddCheckpointsFromSavedCourses, 20261230200512_AddDistanceSchedule,
--         20261230082748_AddRaceInProgressAndDistanceFinish, 20261229200000_StoreResultHundredths
-- 79 bảng nghiệp vụ + bảng __EFMigrationsHistory của từng schema (96 migration, đã đánh dấu
-- là đã chạy, nên API khởi động sẽ KHÔNG migrate lại).
--
-- Cách chạy (DB trống):
--   psql -h localhost -U postgres -d postgres -v ON_ERROR_STOP=1 -f 01_create_schema.sql
--   (Docker) docker exec -i <container_postgres> psql -U postgres -d postgres -v ON_ERROR_STOP=1 < 01_create_schema.sql
-- Sau đó chạy 02_demo_data.sql hoặc seed_accounts_only.sql.
-- Lưu ý: script KHÔNG xoá gì; nếu schema/bảng đã có thì sẽ báo lỗi và rollback.
-- =============================================================================

BEGIN;

--
-- PostgreSQL database dump
--



SET statement_timeout = 0;
SET lock_timeout = 0;
SET idle_in_transaction_session_timeout = 0;
SET client_encoding = 'UTF8';
SET standard_conforming_strings = on;
SELECT pg_catalog.set_config('search_path', '', false);
SET check_function_bodies = false;
SET xmloption = content;
SET client_min_messages = warning;
SET row_security = off;

--
-- Name: audit; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA audit;


--
-- Name: device; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA device;


--
-- Name: event; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA event;


--
-- Name: finance; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA finance;


--
-- Name: iam; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA iam;


--
-- Name: map; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA map;


--
-- Name: payment; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA payment;


--
-- Name: photo; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA photo;


--
-- Name: race_monitoring; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA race_monitoring;


SET default_tablespace = '';

SET default_table_access_method = heap;

--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: audit; Owner: -
--

CREATE TABLE audit."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: audit_entries; Type: TABLE; Schema: audit; Owner: -
--

CREATE TABLE audit.audit_entries (
    id uuid NOT NULL,
    action character varying(100) NOT NULL,
    actor_id character varying(100) NOT NULL,
    resource_type character varying(100) NOT NULL,
    resource_id character varying(100) NOT NULL,
    payload_json text NOT NULL,
    occurred_on_utc timestamp with time zone NOT NULL
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: device; Owner: -
--

CREATE TABLE device."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: device_auth_requests; Type: TABLE; Schema: device; Owner: -
--

CREATE TABLE device.device_auth_requests (
    "Id" uuid NOT NULL,
    "ClientDeviceId" character varying(64) NOT NULL,
    "DeviceCodeHash" character varying(64) NOT NULL,
    "UserCode" character varying(16) NOT NULL,
    "ExpiresAtUtc" timestamp with time zone NOT NULL,
    "ApprovedAtUtc" timestamp with time zone,
    "RunnerUserId" uuid,
    "FailedAttempts" integer NOT NULL,
    "Consumed" boolean NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: linked_devices; Type: TABLE; Schema: device; Owner: -
--

CREATE TABLE device.linked_devices (
    "Id" uuid NOT NULL,
    "RunnerUserId" uuid NOT NULL,
    "ClientDeviceId" character varying(64) NOT NULL,
    "Name" character varying(120) NOT NULL,
    "RefreshTokenHash" character varying(64),
    "LinkedAtUtc" timestamp with time zone NOT NULL,
    "RevokedAtUtc" timestamp with time zone
);


--
-- Name: outbox_messages; Type: TABLE; Schema: device; Owner: -
--

CREATE TABLE device.outbox_messages (
    "Id" uuid NOT NULL,
    "EventType" character varying(500) NOT NULL,
    "Payload" text NOT NULL,
    "OccurredOnUtc" timestamp with time zone NOT NULL,
    "CreatedOnUtc" timestamp with time zone NOT NULL,
    "ProcessedOnUtc" timestamp with time zone
);


--
-- Name: sos_alerts; Type: TABLE; Schema: device; Owner: -
--

CREATE TABLE device.sos_alerts (
    "Id" uuid NOT NULL,
    "RunnerUserId" uuid NOT NULL,
    "LinkedDeviceId" uuid NOT NULL,
    "EventId" uuid,
    "Status" character varying(32) NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "AcknowledgedAtUtc" timestamp with time zone,
    "ResolvedAtUtc" timestamp with time zone
);


--
-- Name: sos_locations; Type: TABLE; Schema: device; Owner: -
--

CREATE TABLE device.sos_locations (
    "Id" uuid NOT NULL,
    "SosAlertId" uuid NOT NULL,
    "Lat" double precision NOT NULL,
    "Lng" double precision NOT NULL,
    "Accuracy" double precision,
    "Battery" integer,
    "RecordedAtUtc" timestamp with time zone NOT NULL,
    "ReceivedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: event_checkpoints; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_checkpoints (
    "Id" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "ExternalId" character varying(64) NOT NULL,
    "Name" character varying(200) NOT NULL,
    "Km" double precision NOT NULL,
    "Lat" double precision NOT NULL,
    "Lng" double precision NOT NULL,
    "Type" character varying(20) NOT NULL,
    "Cutoff" character varying(20),
    "Elevation" integer,
    "SortOrder" integer NOT NULL
);


--
-- Name: event_complaints; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_complaints (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "Content" character varying(2000) NOT NULL,
    "ResponseContent" character varying(2000),
    "Status" character varying(30) NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "RepliedAtUtc" timestamp with time zone,
    "RepliedByUserId" uuid,
    "EvidenceLinksJson" jsonb DEFAULT '{}'::jsonb NOT NULL,
    "Title" character varying(200) DEFAULT ''::character varying NOT NULL,
    "BibNumber" character varying(20),
    "Source" character varying(20) DEFAULT 'Runner'::character varying NOT NULL,
    "Category" character varying(30) DEFAULT 'Other'::character varying NOT NULL
);


--
-- Name: event_distances; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_distances (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "Type" character varying(40) NOT NULL,
    "Name" character varying(200) NOT NULL,
    "DistanceKm" double precision NOT NULL,
    "Capacity" integer NOT NULL,
    "RegisteredCount" integer NOT NULL,
    "Price" numeric(18,2) NOT NULL,
    "Currency" character varying(10) NOT NULL,
    "Color" character varying(20) NOT NULL,
    "RouteGeometryJson" jsonb NOT NULL,
    "EndAt" time without time zone,
    "StartAt" time without time zone,
    "BibPrefix" character varying(12),
    "BibRangeStart" integer,
    "BibRangeEnd" integer,
    "ResultsPublished" boolean DEFAULT false NOT NULL,
    "ResultsPublishedAtUtc" timestamp with time zone,
    "FinishedAtUtc" timestamp with time zone,
    "CheckInClosesAt" timestamp without time zone,
    "CheckInOpensAt" timestamp without time zone,
    "EndDate" date,
    "StartDate" date,
    "StartedAtUtc" timestamp with time zone
);


--
-- Name: event_documents; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_documents (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "DocumentKey" character varying(64) NOT NULL,
    "Title" character varying(200) NOT NULL,
    "FileName" character varying(255),
    "FileUrl" character varying(500),
    "Required" boolean NOT NULL,
    "UploadedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: event_prize_awards; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_prize_awards (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "PrizeId" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "RunnerUserId" uuid NOT NULL,
    "Gender" character varying(10) NOT NULL,
    "Rank" integer NOT NULL,
    "Title" character varying(100) NOT NULL,
    "Amount" numeric(18,2) NOT NULL,
    "Reward" character varying(500),
    "Status" character varying(20) NOT NULL,
    "BankName" character varying(120),
    "BankAccountNumber" character varying(50),
    "BankAccountHolder" character varying(120),
    "BankUpdatedAtUtc" timestamp with time zone,
    "NotifiedAtUtc" timestamp with time zone NOT NULL,
    "PaidAtUtc" timestamp with time zone,
    "PaidByUserId" uuid,
    "NotReceivedAtUtc" timestamp with time zone,
    "NotReceivedCount" integer NOT NULL,
    "ReceivedAtUtc" timestamp with time zone,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "LegacyPaid" boolean DEFAULT false NOT NULL
);


--
-- Name: event_prizes; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_prizes (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "Gender" character varying(10) NOT NULL,
    "Rank" integer NOT NULL,
    "Title" character varying(100) NOT NULL,
    "Amount" numeric(18,2) NOT NULL,
    "Reward" character varying(500),
    "CreatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: event_registration_checkpoint_passages; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_registration_checkpoint_passages (
    "Id" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "CheckpointId" uuid NOT NULL,
    "PassedAtUtc" timestamp with time zone NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: event_registration_race_status_changes; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_registration_race_status_changes (
    "Id" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "PreviousStatus" character varying(20) NOT NULL,
    "Status" character varying(20) NOT NULL,
    "Reason" character varying(1000) NOT NULL,
    "ChangedByUserId" uuid NOT NULL,
    "ChangedAtUtc" timestamp with time zone NOT NULL,
    "CheckpointExternalId" character varying(120),
    "SimulationRunId" uuid
);


--
-- Name: event_registration_timeline; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_registration_timeline (
    "Id" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "Step" character varying(40) NOT NULL,
    "OccurredAtUtc" timestamp with time zone NOT NULL,
    "ActorUserId" uuid,
    "Note" character varying(1000)
);


--
-- Name: event_registrations; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_registrations (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "Status" character varying(40) NOT NULL,
    "FullName" character varying(100) NOT NULL,
    "Email" character varying(100) NOT NULL,
    "Phone" character varying(20) NOT NULL,
    "DateOfBirth" date,
    "Gender" character varying(20),
    "IdNumber" character varying(30),
    "HeightCm" integer,
    "WeightKg" integer,
    "BloodType" character varying(10),
    "EmergencyName" character varying(100),
    "EmergencyPhone" character varying(20),
    "ShirtType" character varying(80),
    "ShirtSize" character varying(20),
    "ShirtColor" character varying(80),
    "MedicalCodesJson" jsonb NOT NULL,
    "HealthCertFileName" character varying(255),
    "HealthCertUrl" character varying(2000),
    "LiabilityAccepted" boolean NOT NULL,
    "LiabilityAcceptedAtUtc" timestamp with time zone,
    "RejectionReason" character varying(1000),
    "BibNumber" character varying(30),
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "QuotedAmount" numeric(18,2),
    "QuotedPhaseKey" character varying(64),
    "QuotedPhaseName" character varying(120),
    "CheckedInAtUtc" timestamp with time zone,
    "CheckedInByUserId" uuid,
    "FinishedAtUtc" timestamp with time zone,
    "ResultSeconds" numeric(12,2),
    "StartedAtUtc" timestamp with time zone,
    "RaceStatus" character varying(20) DEFAULT 'NotStarted'::character varying NOT NULL,
    "SlotHeldUntilUtc" timestamp with time zone,
    "KitOutsideWindowReason" character varying(500),
    "KitProxyIdNumber" character varying(30),
    "KitProxyName" character varying(150),
    "KitCollectedAtUtc" timestamp with time zone,
    "KitCollectedByUserId" uuid,
    "KitNotReceivedNote" character varying(500),
    "KitNotReceivedReportedAtUtc" timestamp with time zone,
    "StartChipAtUtc" timestamp with time zone,
    "GroupId" uuid,
    "IdNumberNormalized" character varying(30),
    "IsProxy" boolean DEFAULT false NOT NULL,
    "BibName" character varying(40),
    "ClaimExpiresAtUtc" timestamp with time zone,
    "ClaimQueuedAtUtc" timestamp with time zone,
    "ClaimRetryAtUtc" timestamp with time zone,
    "ClaimSentAtUtc" timestamp with time zone,
    "ClaimedAtUtc" timestamp with time zone,
    "ParticipantUserId" uuid,
    "RecipientEmailNormalized" character varying(100),
    "RequiresTicketClaim" boolean DEFAULT false NOT NULL,
    "TicketRevision" uuid,
    "TicketSuspended" boolean DEFAULT false NOT NULL,
    "KitPhotoExpiresAtUtc" timestamp with time zone,
    "KitPhotoKey" uuid,
    "TicketActivatedAtUtc" timestamp with time zone,
    "Medication" character varying(200),
    "KitSupportOutcome" character varying(30),
    "KitSupportPhotoExpiresAtUtc" timestamp with time zone,
    "KitSupportPhotoKey" uuid,
    "KitSupportResolutionNote" character varying(500),
    "KitSupportResolvedAtUtc" timestamp with time zone,
    "KitSupportResolvedByName" character varying(200),
    "KitSupportResolvedByUserId" uuid
);


--
-- Name: event_reports; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_reports (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "ReporterUserId" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "ReporterName" character varying(200) NOT NULL,
    "ReporterEmail" character varying(256) NOT NULL,
    "Category" character varying(30) NOT NULL,
    "Title" character varying(200) NOT NULL,
    "Content" character varying(2000) NOT NULL,
    "EvidenceLinksJson" jsonb NOT NULL,
    "Status" character varying(20) NOT NULL,
    "ManagerNote" character varying(1000),
    "HandledByUserId" uuid,
    "HandledAtUtc" timestamp with time zone,
    "CreatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: event_staff_members; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_staff_members (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "Role" character varying(40) NOT NULL,
    "Status" character varying(40) NOT NULL,
    "UserId" uuid,
    "StationId" character varying(120),
    "StationLabel" character varying(300),
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "StationsJson" jsonb DEFAULT '[]'::jsonb NOT NULL,
    "OrganizerStaffId" uuid NOT NULL,
    "DistanceId" uuid
);


--
-- Name: event_supplies; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_supplies (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "Name" character varying(200) NOT NULL,
    "Quantity" integer NOT NULL,
    "Unit" character varying(32) NOT NULL,
    "Notes" character varying(1000),
    "SortOrder" integer NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: event_suspension_appeals; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_suspension_appeals (
    "Id" uuid NOT NULL,
    "SuspensionId" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "OrganizerUserId" uuid NOT NULL,
    "Message" character varying(2000) NOT NULL,
    "EvidenceLinksJson" jsonb NOT NULL,
    "SubmittedAtUtc" timestamp with time zone NOT NULL,
    "Status" character varying(20) NOT NULL,
    "DecidedByUserId" uuid,
    "DecidedAtUtc" timestamp with time zone,
    "DecisionNote" character varying(1000)
);


--
-- Name: event_suspensions; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.event_suspensions (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "PreviousStatus" character varying(30) NOT NULL,
    "Reason" character varying(1000) NOT NULL,
    "SuspendedByUserId" uuid NOT NULL,
    "SuspendedAtUtc" timestamp with time zone NOT NULL,
    "Status" character varying(20) NOT NULL,
    "LiftedAtUtc" timestamp with time zone,
    "LiftedByUserId" uuid
);


--
-- Name: notification_dispatches; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.notification_dispatches (
    id uuid NOT NULL,
    dispatch_key character varying(240) NOT NULL,
    event_id uuid,
    user_id uuid NOT NULL,
    notification_type character varying(60) NOT NULL,
    channel character varying(30) NOT NULL,
    sent_at_utc timestamp with time zone NOT NULL
);


--
-- Name: organizer_staff; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.organizer_staff (
    "Id" uuid NOT NULL,
    "OrganizerUserId" uuid NOT NULL,
    "UserId" uuid,
    "Email" character varying(100) NOT NULL,
    "Role" character varying(40) NOT NULL,
    "Status" character varying(40) NOT NULL,
    "FullName" character varying(100) NOT NULL,
    "Phone" character varying(30),
    "ActivatedAtUtc" timestamp with time zone,
    "RemovedAtUtc" timestamp with time zone,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: package_capacity_options; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.package_capacity_options (
    "Id" uuid NOT NULL,
    "Name" character varying(120) NOT NULL,
    "MaxParticipants" integer NOT NULL,
    "AddOnFee" numeric(15,2) NOT NULL,
    "Status" character varying(20) NOT NULL,
    "SortOrder" integer NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "EffectiveFromUtc" timestamp with time zone,
    "EffectiveToUtc" timestamp with time zone
);


--
-- Name: package_duration_options; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.package_duration_options (
    "Id" uuid NOT NULL,
    "Name" character varying(120) NOT NULL,
    "Months" integer NOT NULL,
    "Price" numeric(15,2) NOT NULL,
    "Status" character varying(20) NOT NULL,
    "SortOrder" integer NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "EffectiveFromUtc" timestamp with time zone,
    "EffectiveToUtc" timestamp with time zone
);


--
-- Name: package_purchases; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.package_purchases (
    "Id" uuid NOT NULL,
    "OrganizerUserId" uuid NOT NULL,
    "OrgName" character varying(200) NOT NULL,
    "OrgIntro" character varying(2000),
    "OrgAddress" character varying(500),
    "InvoiceInfo" character varying(1000),
    "DurationMonths" integer NOT NULL,
    "ParticipantCap" integer NOT NULL,
    "PromoCode" character varying(50),
    "BasePrice" numeric(15,2) NOT NULL,
    "CapacityFee" numeric(15,2) NOT NULL,
    "Discount" numeric(15,2) NOT NULL,
    "TotalAmount" numeric(15,2) NOT NULL,
    "Currency" character varying(10) NOT NULL,
    "Status" character varying(40) NOT NULL,
    "PaymentId" uuid,
    "CreatedEventId" uuid,
    "PackageExpiresAtUtc" timestamp with time zone,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: prize_evidence; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.prize_evidence (
    "Id" uuid NOT NULL,
    "AwardId" uuid NOT NULL,
    "UploaderId" uuid NOT NULL,
    "Attempt" integer NOT NULL,
    "Purpose" text NOT NULL,
    "ContentType" text NOT NULL,
    "Digest" text NOT NULL,
    "UploadedAtUtc" timestamp with time zone NOT NULL,
    "AttachedAtUtc" timestamp with time zone,
    "FileUrl" text,
    "ObjectKey" text
);


--
-- Name: prize_evidence_content; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.prize_evidence_content (
    "Id" uuid NOT NULL,
    "Bytes" bytea NOT NULL
);


--
-- Name: promo_codes; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.promo_codes (
    "Id" uuid NOT NULL,
    "Code" character varying(50) NOT NULL,
    "PercentOff" numeric(5,4) NOT NULL,
    "Status" character varying(20) NOT NULL,
    "ExpiresAtUtc" timestamp with time zone,
    "MaxRedemptions" integer,
    "UsedCount" integer NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: race_events; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.race_events (
    "Id" uuid NOT NULL,
    "OrganizerUserId" uuid NOT NULL,
    "Name" character varying(200) NOT NULL,
    "Tagline" character varying(500),
    "Location" character varying(300) NOT NULL,
    coord_lat double precision NOT NULL,
    coord_lng double precision NOT NULL,
    "EventDate" date NOT NULL,
    "StartTime" time without time zone,
    "Status" character varying(40) NOT NULL,
    org_name character varying(200) NOT NULL,
    org_legal_entity character varying(200),
    org_email character varying(100) NOT NULL,
    org_phone character varying(30) NOT NULL,
    org_website character varying(300),
    org_verified boolean NOT NULL,
    org_account_holder character varying(200),
    org_account_number character varying(50),
    org_bank_name character varying(100),
    org_bank_branch character varying(100),
    org_swift character varying(20),
    org_transfer_note character varying(300),
    "TotalRunnersCap" integer NOT NULL,
    weather_temp character varying(40),
    weather_condition character varying(100),
    weather_humidity character varying(40),
    permit_file_url character varying(500),
    permit_file_name character varying(255),
    permit_number character varying(100),
    permit_authority character varying(200),
    permit_issue_date date,
    permit_valid_until date,
    "TicketPricingJson" jsonb NOT NULL,
    "MerchandiseJson" jsonb NOT NULL,
    "RulesJson" jsonb NOT NULL,
    "Description" character varying(4000),
    "RejectionReason" character varying(1000),
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "SubmittedAtUtc" timestamp with time zone,
    "ReviewedAtUtc" timestamp with time zone,
    "BannerImage" character varying(1000),
    "PackageExpiresAtUtc" timestamp with time zone,
    "PackagePurchaseId" uuid,
    "RegistrationClosesAtUtc" timestamp with time zone,
    "RegistrationOpensAtUtc" timestamp with time zone,
    "EndDate" date,
    "BibPrefix" character varying(12),
    "BibRangeStart" integer,
    "BibRangeEnd" integer,
    "KitPickupClosesAt" timestamp without time zone,
    "KitPickupLocation" character varying(300),
    "KitPickupOpensAt" timestamp without time zone,
    "ApparelJson" jsonb DEFAULT '{}'::jsonb NOT NULL,
    "CancellationReason" character varying(1000),
    "CancelledAtUtc" timestamp with time zone
);


--
-- Name: registration_groups; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.registration_groups (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "OwnerUserId" uuid NOT NULL,
    "Status" character varying(30) NOT NULL,
    "MemberCount" integer NOT NULL,
    "TotalAmount" numeric(18,2) NOT NULL,
    "Currency" character varying(10) NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: simulation_checkpoint_exports; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.simulation_checkpoint_exports (
    "RunId" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "CheckpointId" text NOT NULL,
    "SubmittedAtUtc" timestamp with time zone NOT NULL,
    "Payload" jsonb NOT NULL
);


--
-- Name: simulation_journal; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.simulation_journal (
    "Sequence" bigint NOT NULL,
    "Id" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "CheckpointId" text NOT NULL,
    "OperationId" uuid NOT NULL,
    "Payload" jsonb NOT NULL
);


--
-- Name: simulation_journal_Sequence_seq; Type: SEQUENCE; Schema: event; Owner: -
--

ALTER TABLE event.simulation_journal ALTER COLUMN "Sequence" ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME event."simulation_journal_Sequence_seq"
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: simulation_run_checkpoint_history; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.simulation_run_checkpoint_history (
    "Id" uuid NOT NULL,
    "SimulationRunResultId" uuid NOT NULL,
    "CheckpointExternalId" character varying(64) NOT NULL,
    "EventCheckpointId" uuid,
    "CheckpointName" character varying(200) NOT NULL,
    "CheckpointType" character varying(20) NOT NULL,
    "CheckpointKm" double precision NOT NULL,
    "Sequence" integer NOT NULL,
    "SimMicroseconds" bigint NOT NULL,
    "PassedAtUtc" timestamp with time zone NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "CK_sim_run_cp_hist_CheckpointKm" CHECK (("CheckpointKm" >= (0)::double precision)),
    CONSTRAINT "CK_sim_run_cp_hist_Sequence" CHECK (("Sequence" >= 0)),
    CONSTRAINT "CK_sim_run_cp_hist_SimMicroseconds" CHECK (("SimMicroseconds" >= 0))
);


--
-- Name: simulation_run_results; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.simulation_run_results (
    "Id" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "BibNumber" character varying(30) NOT NULL,
    "RunnerName" character varying(100) NOT NULL,
    "DistanceKm" double precision NOT NULL,
    "ResultSeconds" numeric(12,2) NOT NULL,
    "FinishSimMicroseconds" bigint NOT NULL,
    "OfficialStartAtUtc" timestamp with time zone NOT NULL,
    "FinishedAtUtc" timestamp with time zone NOT NULL,
    "CommittedAtUtc" timestamp with time zone NOT NULL,
    "CommittedByUserId" uuid NOT NULL,
    "Seed" integer NOT NULL,
    "ExpectedCheckpointCount" integer NOT NULL,
    "RecordedCheckpointCount" integer NOT NULL,
    "Status" character varying(20) DEFAULT 'Active'::character varying NOT NULL,
    "InvalidatedAtUtc" timestamp with time zone,
    "InvalidatedByUserId" uuid,
    "InvalidationReason" character varying(500),
    "SupersededAtUtc" timestamp with time zone,
    "SupersededByResultId" uuid,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "CK_simulation_run_results_ActiveLife" CHECK (((("Status")::text <> 'Active'::text) OR (("InvalidatedAtUtc" IS NULL) AND ("InvalidatedByUserId" IS NULL) AND ("InvalidationReason" IS NULL) AND ("SupersededAtUtc" IS NULL) AND ("SupersededByResultId" IS NULL)))),
    CONSTRAINT "CK_simulation_run_results_DistanceKm" CHECK (("DistanceKm" > (0)::double precision)),
    CONSTRAINT "CK_simulation_run_results_ExpectedCpCount" CHECK (("ExpectedCheckpointCount" >= 2)),
    CONSTRAINT "CK_simulation_run_results_FinishAfterStart" CHECK (("FinishedAtUtc" >= "OfficialStartAtUtc")),
    CONSTRAINT "CK_simulation_run_results_FinishSimUs" CHECK (("FinishSimMicroseconds" >= 0)),
    CONSTRAINT "CK_simulation_run_results_InvalidLife" CHECK (((("Status")::text <> 'Invalidated'::text) OR (("InvalidatedAtUtc" IS NOT NULL) AND ("SupersededAtUtc" IS NULL) AND ("SupersededByResultId" IS NULL)))),
    CONSTRAINT "CK_simulation_run_results_RecordedCpCount" CHECK (("RecordedCheckpointCount" >= 0)),
    CONSTRAINT "CK_simulation_run_results_RecordedLteExp" CHECK (("RecordedCheckpointCount" <= "ExpectedCheckpointCount")),
    CONSTRAINT "CK_simulation_run_results_ResultSeconds" CHECK (("ResultSeconds" >= (0)::numeric)),
    CONSTRAINT "CK_simulation_run_results_Status" CHECK ((("Status")::text = ANY ((ARRAY['Active'::character varying, 'Invalidated'::character varying, 'Superseded'::character varying])::text[]))),
    CONSTRAINT "CK_simulation_run_results_SupersedeLife" CHECK (((("Status")::text <> 'Superseded'::text) OR (("SupersededAtUtc" IS NOT NULL) AND ("InvalidatedAtUtc" IS NULL) AND ("InvalidatedByUserId" IS NULL) AND ("InvalidationReason" IS NULL)))),
    CONSTRAINT "CK_simulation_run_results_SupersedeSelf" CHECK ((("SupersededByResultId" IS NULL) OR ("SupersededByResultId" <> "Id")))
);


--
-- Name: user_notifications; Type: TABLE; Schema: event; Owner: -
--

CREATE TABLE event.user_notifications (
    id uuid NOT NULL,
    user_id uuid NOT NULL,
    event_id uuid,
    category character varying(60) NOT NULL,
    title character varying(200) NOT NULL,
    body character varying(500) NOT NULL,
    click_url character varying(300),
    is_read boolean NOT NULL,
    read_at_utc timestamp with time zone,
    created_at_utc timestamp with time zone NOT NULL
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: finance; Owner: -
--

CREATE TABLE finance."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: event_ledgers; Type: TABLE; Schema: finance; Owner: -
--

CREATE TABLE finance.event_ledgers (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "OrganizerUserId" uuid NOT NULL,
    "EventName" character varying(300) NOT NULL,
    "Currency" character varying(10) NOT NULL,
    "TicketsSold" integer NOT NULL,
    "GrossRevenue" numeric(18,2) NOT NULL,
    "RefundedTotal" numeric(18,2) NOT NULL,
    "WithdrawnTotal" numeric(18,2) NOT NULL,
    "PayoutPending" numeric(18,2) NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "RefundPending" numeric(18,2) DEFAULT 0.0 NOT NULL
);


--
-- Name: organizer_bank_accounts; Type: TABLE; Schema: finance; Owner: -
--

CREATE TABLE finance.organizer_bank_accounts (
    "Id" uuid NOT NULL,
    "OrganizerUserId" uuid NOT NULL,
    "BankName" character varying(120) NOT NULL,
    "AccountNumber" character varying(50) NOT NULL,
    "AccountHolderName" character varying(120) NOT NULL,
    "Branch" character varying(120),
    "TransferNote" character varying(300),
    "Bin" character varying(20),
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "VerifiedAtUtc" timestamp with time zone
);


--
-- Name: payout_requests; Type: TABLE; Schema: finance; Owner: -
--

CREATE TABLE finance.payout_requests (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "OrganizerUserId" uuid NOT NULL,
    "EventName" character varying(300) NOT NULL,
    "Amount" numeric(18,2) NOT NULL,
    "Note" text,
    "Status" character varying(40) NOT NULL,
    "RejectReason" text,
    "BankName" character varying(120) NOT NULL,
    "AccountNumber" character varying(50) NOT NULL,
    "AccountHolderName" character varying(120) NOT NULL,
    "Branch" character varying(120),
    "TransferNote" character varying(300),
    "ReceiptUrl" character varying(1000),
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "TransferredAtUtc" timestamp with time zone,
    "Bin" character varying(20)
);


--
-- Name: platform_settings; Type: TABLE; Schema: finance; Owner: -
--

CREATE TABLE finance.platform_settings (
    "Id" uuid NOT NULL,
    "PlatformFeePercent" numeric(5,2) NOT NULL,
    "PreEventWithdrawPercent" numeric(5,2) NOT NULL,
    "PostEventWithdrawPercent" numeric(5,2) NOT NULL,
    "MinPayoutAmount" numeric(18,2) NOT NULL,
    "FullRefundPercent" numeric(5,2) NOT NULL,
    "PartialRefundPercent" numeric(5,2) NOT NULL,
    "AllowRefundAfterEventStart" boolean NOT NULL,
    "Notes" character varying(2000),
    "UpdatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: refund_requests; Type: TABLE; Schema: finance; Owner: -
--

CREATE TABLE finance.refund_requests (
    "Id" uuid NOT NULL,
    "PaymentId" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "PaidAmount" numeric(18,2) NOT NULL,
    "RefundAmount" numeric(18,2) NOT NULL,
    "RefundPercent" numeric(5,2) NOT NULL,
    "Reason" character varying(1000) NOT NULL,
    "Status" character varying(40) NOT NULL,
    "RejectReason" character varying(1000),
    "AutoFromOrganizerReject" boolean NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "IsSystemErrorClaim" boolean DEFAULT false NOT NULL,
    "AccountHolderName" character varying(120),
    "AccountNumber" character varying(50),
    "ApprovedAtUtc" timestamp with time zone,
    "ApprovedBy" uuid,
    "BankName" character varying(120),
    "ReceiptUrl" character varying(2000),
    "TransferredAtUtc" timestamp with time zone,
    "TransferredBy" uuid,
    "Bin" character varying(20)
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: iam; Owner: -
--

CREATE TABLE iam."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: email_otps; Type: TABLE; Schema: iam; Owner: -
--

CREATE TABLE iam.email_otps (
    id uuid NOT NULL,
    user_id uuid,
    email character varying(100) NOT NULL,
    purpose smallint NOT NULL,
    code_hash character varying(128) NOT NULL,
    expires_on_utc timestamp with time zone NOT NULL,
    attempt_count integer NOT NULL,
    consumed_on_utc timestamp with time zone,
    created_on_utc timestamp with time zone NOT NULL
);


--
-- Name: identity_photos; Type: TABLE; Schema: iam; Owner: -
--

CREATE TABLE iam.identity_photos (
    user_id uuid NOT NULL,
    document_type character varying(20) NOT NULL,
    is_guardian_document boolean NOT NULL,
    storage_key character varying(100) NOT NULL,
    qr_id_number character varying(12),
    qr_full_name character varying(100),
    qr_date_of_birth date,
    qr_gender smallint,
    consent_at_utc timestamp with time zone NOT NULL,
    consent_version character varying(20) NOT NULL,
    uploaded_at_utc timestamp with time zone NOT NULL
);


--
-- Name: outbox_messages; Type: TABLE; Schema: iam; Owner: -
--

CREATE TABLE iam.outbox_messages (
    id uuid NOT NULL,
    event_type character varying(500) NOT NULL,
    payload text NOT NULL,
    occurred_on_utc timestamp with time zone NOT NULL,
    created_on_utc timestamp with time zone NOT NULL,
    processed_on_utc timestamp with time zone
);


--
-- Name: profiles; Type: TABLE; Schema: iam; Owner: -
--

CREATE TABLE iam.profiles (
    user_id uuid NOT NULL,
    description character varying(255),
    contact_email character varying(100),
    contact_phone character varying(100),
    verification_status smallint NOT NULL,
    verified_at timestamp with time zone,
    verified_by character varying(100),
    avatar_url character varying(500)
);


--
-- Name: roles; Type: TABLE; Schema: iam; Owner: -
--

CREATE TABLE iam.roles (
    role_id uuid NOT NULL,
    role_name character varying(50) NOT NULL,
    description character varying(255)
);


--
-- Name: user_device_tokens; Type: TABLE; Schema: iam; Owner: -
--

CREATE TABLE iam.user_device_tokens (
    id uuid NOT NULL,
    user_id uuid NOT NULL,
    token character varying(512) NOT NULL,
    platform character varying(20) NOT NULL,
    device_label character varying(120),
    created_at_utc timestamp with time zone NOT NULL,
    last_seen_at_utc timestamp with time zone NOT NULL
);


--
-- Name: users; Type: TABLE; Schema: iam; Owner: -
--

CREATE TABLE iam.users (
    user_id uuid NOT NULL,
    email character varying(100) NOT NULL,
    role_id uuid NOT NULL,
    password_hash character varying(255) NOT NULL,
    full_name character varying(100) NOT NULL,
    phone character varying(20),
    date_of_birth date,
    gender smallint NOT NULL,
    status smallint NOT NULL,
    email_verified boolean NOT NULL,
    created_at timestamp with time zone NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    username character varying(50) NOT NULL,
    must_change_password boolean DEFAULT false NOT NULL,
    id_number character varying(30),
    created_from_ticket_claim boolean DEFAULT false NOT NULL
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: map; Owner: -
--

CREATE TABLE map."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: outbox_messages; Type: TABLE; Schema: map; Owner: -
--

CREATE TABLE map.outbox_messages (
    "Id" uuid NOT NULL,
    "EventType" character varying(500) NOT NULL,
    "Payload" text NOT NULL,
    "OccurredOnUtc" timestamp with time zone NOT NULL,
    "CreatedOnUtc" timestamp with time zone NOT NULL,
    "ProcessedOnUtc" timestamp with time zone
);


--
-- Name: race_courses; Type: TABLE; Schema: map; Owner: -
--

CREATE TABLE map.race_courses (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "Title" character varying(200) NOT NULL,
    "DistanceKm" double precision NOT NULL,
    "CourseJson" jsonb NOT NULL,
    "UpdatedByUserId" uuid NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: payment; Owner: -
--

CREATE TABLE payment."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: outbox_messages; Type: TABLE; Schema: payment; Owner: -
--

CREATE TABLE payment.outbox_messages (
    "Id" uuid NOT NULL,
    "EventType" character varying(500) NOT NULL,
    "Payload" text NOT NULL,
    "OccurredOnUtc" timestamp with time zone NOT NULL,
    "CreatedOnUtc" timestamp with time zone NOT NULL,
    "ProcessedOnUtc" timestamp with time zone
);


--
-- Name: payment_transactions; Type: TABLE; Schema: payment; Owner: -
--

CREATE TABLE payment.payment_transactions (
    "Id" uuid NOT NULL,
    "PaymentId" uuid NOT NULL,
    "TransactionCode" character varying(100) NOT NULL,
    "GatewayTransactionId" character varying(255),
    "TransactionType" character varying(50) NOT NULL,
    "Status" character varying(40) NOT NULL,
    "Amount" numeric(15,2) NOT NULL,
    "RawResponseJson" jsonb,
    "CreatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: payments; Type: TABLE; Schema: payment; Owner: -
--

CREATE TABLE payment.payments (
    "Id" uuid NOT NULL,
    "RegistrationId" uuid,
    "UserId" uuid NOT NULL,
    "Amount" numeric(15,2) NOT NULL,
    "Currency" character varying(10) NOT NULL,
    "PaymentMethod" character varying(50),
    "Status" character varying(40) NOT NULL,
    "PaymentGateway" character varying(100),
    "TransactionReference" character varying(255),
    "OrderCode" bigint NOT NULL,
    "CheckoutUrl" character varying(1000),
    "PaidAtUtc" timestamp with time zone,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "Purpose" character varying(40) DEFAULT 'Registration'::character varying NOT NULL,
    "ReferenceId" uuid,
    "DiscountAmount" numeric(15,2),
    "ListAmount" numeric(15,2),
    "PromoCode" character varying(50),
    "ParentPaymentId" uuid
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: photo; Owner: -
--

CREATE TABLE photo."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: ocr_configs; Type: TABLE; Schema: photo; Owner: -
--

CREATE TABLE photo.ocr_configs (
    "Id" uuid NOT NULL,
    "ThresholdAuto" double precision NOT NULL,
    "ThresholdReviewMin" double precision NOT NULL,
    "WeightModel" double precision NOT NULL,
    "WeightMatch" double precision NOT NULL,
    "MatchAutoMin" double precision NOT NULL,
    "MatchReviewMin" double precision NOT NULL,
    "MatchBoostMax" double precision NOT NULL,
    "AmbiguousPenalty" double precision NOT NULL,
    "AmbiguousDelta" double precision NOT NULL,
    "ReportSoftCap" double precision NOT NULL,
    "WorkerMaxParallel" integer NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedByUserId" uuid
);


--
-- Name: photo_disputes; Type: TABLE; Schema: photo; Owner: -
--

CREATE TABLE photo.photo_disputes (
    "Id" uuid NOT NULL,
    "PhotoId" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "ReporterUserId" uuid NOT NULL,
    "Reason" character varying(1000) NOT NULL,
    "Status" character varying(16) NOT NULL,
    "ReviewerUserId" uuid,
    "ReviewNote" character varying(1000),
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "ReviewedAtUtc" timestamp with time zone,
    "Kind" character varying(16) DEFAULT 'WrongTag'::character varying NOT NULL
);


--
-- Name: photo_tags; Type: TABLE; Schema: photo; Owner: -
--

CREATE TABLE photo.photo_tags (
    "Id" uuid NOT NULL,
    "PhotoId" uuid NOT NULL,
    "BibNormalized" character varying(30) NOT NULL,
    "Confidence" double precision NOT NULL,
    "BboxJson" character varying(128),
    "Source" character varying(16) NOT NULL
);


--
-- Name: photos; Type: TABLE; Schema: photo; Owner: -
--

CREATE TABLE photo.photos (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "UploadedByUserId" uuid NOT NULL,
    "Url" character varying(2000) NOT NULL,
    "ContentSha256" character varying(64),
    "OriginalFileName" character varying(260),
    "ContentType" character varying(128),
    "SizeBytes" bigint,
    "Zone" character varying(64),
    "Status" character varying(32) NOT NULL,
    "DiscardReason" character varying(500),
    "OcrJobId" character varying(64),
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "UpdatedAtUtc" timestamp with time zone NOT NULL,
    "IsPublished" boolean DEFAULT false NOT NULL,
    "PublishedAtUtc" timestamp with time zone,
    "OcrCompletedAtUtc" timestamp with time zone,
    "OcrDurationMs" integer,
    "OcrStartedAtUtc" timestamp with time zone
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: aid_station_inventories; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.aid_station_inventories (
    "Id" uuid NOT NULL,
    "AidStationId" uuid NOT NULL,
    "SupplyItemId" uuid NOT NULL,
    "QuantityAvailable" numeric(18,3) NOT NULL,
    "LastUpdatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "CK_aid_station_inventories_QuantityAvailable" CHECK (("QuantityAvailable" >= (0)::numeric))
);


--
-- Name: aid_station_supply_transactions; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.aid_station_supply_transactions (
    "Id" uuid NOT NULL,
    "AidStationInventoryId" uuid NOT NULL,
    "TransactionType" character varying(32) NOT NULL,
    "Quantity" numeric(18,3) NOT NULL,
    "OccurredAtUtc" timestamp with time zone NOT NULL,
    "RecordedBy" uuid,
    "Notes" text,
    CONSTRAINT "CK_aid_station_supply_transactions_Quantity" CHECK (("Quantity" > (0)::numeric))
);


--
-- Name: aid_stations; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.aid_stations (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "CheckpointId" uuid,
    "Name" character varying(200) NOT NULL,
    "Latitude" double precision NOT NULL,
    "Longitude" double precision NOT NULL,
    "Status" character varying(32) NOT NULL
);


--
-- Name: broom_wagon_checkpoint_logs; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.broom_wagon_checkpoint_logs (
    "Id" uuid NOT NULL,
    "BroomWagonId" uuid NOT NULL,
    "CheckpointId" uuid NOT NULL,
    "RecordedAtUtc" timestamp with time zone NOT NULL,
    "ScanMethod" character varying(20) NOT NULL,
    "RecordedBy" uuid,
    "Notes" text
);


--
-- Name: broom_wagons; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.broom_wagons (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "VehicleCode" character varying(50) NOT NULL,
    "VehicleType" character varying(50),
    "Status" character varying(32) NOT NULL,
    "Notes" text
);


--
-- Name: checkpoint_scans; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.checkpoint_scans (
    "Id" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "CheckpointId" uuid NOT NULL,
    "ScannedAtUtc" timestamp with time zone NOT NULL,
    "ScanMethod" character varying(20) NOT NULL
);


--
-- Name: contingency_incidents; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.contingency_incidents (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "ContingencyPlanId" uuid,
    "IncidentType" character varying(32) NOT NULL,
    "Severity" character varying(32) NOT NULL,
    "Description" text NOT NULL,
    "DetectedAtUtc" timestamp with time zone NOT NULL,
    "Status" character varying(32) NOT NULL,
    "ResolvedAtUtc" timestamp with time zone
);


--
-- Name: contingency_plans; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.contingency_plans (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "PlanType" character varying(32) NOT NULL,
    "Name" character varying(200) NOT NULL,
    "Description" text NOT NULL,
    "TriggerCondition" text,
    "Status" character varying(32) NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "CreatedBy" uuid
);


--
-- Name: cutoff_warnings; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.cutoff_warnings (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "EventName" character varying(200) NOT NULL,
    "DistanceId" uuid NOT NULL,
    "DistanceName" character varying(200) NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "BibNumber" character varying(30) NOT NULL,
    "RunnerName" character varying(200) NOT NULL,
    "CheckpointId" uuid NOT NULL,
    "CheckpointName" character varying(200) NOT NULL,
    "CheckpointKm" double precision NOT NULL,
    "CheckpointSortOrder" integer NOT NULL,
    "CutoffAtUtc" timestamp with time zone NOT NULL,
    "LastCheckpointId" uuid,
    "LastCheckpointName" character varying(200),
    "LastPassedAtUtc" timestamp with time zone,
    "DetectedAtUtc" timestamp with time zone NOT NULL,
    "Status" character varying(32) NOT NULL,
    "ResolvedAtUtc" timestamp with time zone,
    "Resolution" character varying(32),
    "ResolvedByScanId" uuid,
    "DismissedAtUtc" timestamp with time zone,
    "DismissedByUserId" uuid,
    "DismissalNote" character varying(500)
);


--
-- Name: emergency_assignments; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.emergency_assignments (
    "Id" uuid NOT NULL,
    "EmergencyResponseId" uuid NOT NULL,
    "EmergencyResourceId" uuid NOT NULL,
    "AssignedAtUtc" timestamp with time zone NOT NULL,
    "AcceptedAtUtc" timestamp with time zone,
    "ArrivedAtUtc" timestamp with time zone,
    "CompletedAtUtc" timestamp with time zone,
    "Status" character varying(32) NOT NULL,
    "Notes" text
);


--
-- Name: emergency_decisions; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.emergency_decisions (
    "Id" uuid NOT NULL,
    "ContingencyIncidentId" uuid NOT NULL,
    "DecisionType" character varying(32) NOT NULL,
    "DecisionDetails" text NOT NULL,
    "DecidedBy" uuid NOT NULL,
    "DecidedAtUtc" timestamp with time zone NOT NULL,
    "EffectiveAtUtc" timestamp with time zone
);


--
-- Name: emergency_resources; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.emergency_resources (
    "Id" uuid NOT NULL,
    "EventId" uuid,
    "ResourceCode" character varying(50) NOT NULL,
    "ResourceType" character varying(32) NOT NULL,
    "Name" character varying(200) NOT NULL,
    "Status" character varying(32) NOT NULL,
    "Notes" text
);


--
-- Name: emergency_responses; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.emergency_responses (
    "Id" uuid NOT NULL,
    "SourceSosAlertId" uuid NOT NULL,
    "IncidentType" character varying(32) NOT NULL,
    "Priority" character varying(32) NOT NULL,
    "Status" character varying(32) NOT NULL,
    "AssignedAtUtc" timestamp with time zone,
    "ResolvedAtUtc" timestamp with time zone,
    "ResolutionNotes" text,
    "CancellationReason" text,
    "CancelledAtUtc" timestamp with time zone
);


--
-- Name: ops_notifications; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.ops_notifications (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "EventName" character varying(200) NOT NULL,
    "Type" character varying(40) NOT NULL,
    "RegistrationId" uuid,
    "BibNumber" character varying(30),
    "RunnerName" character varying(200),
    "DistanceName" character varying(200),
    "Detail" character varying(1000),
    "OccurredAtUtc" timestamp with time zone NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: race_event_logs; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.race_event_logs (
    "Id" uuid NOT NULL,
    "Sequence" bigint NOT NULL,
    "EventId" uuid NOT NULL,
    "EventDistanceId" uuid,
    "EventType" character varying(32) NOT NULL,
    "OccurredAtUtc" timestamp with time zone NOT NULL,
    "RecordedAtUtc" timestamp with time zone NOT NULL,
    "BibNumber" character varying(30),
    "CheckpointId" uuid,
    "RegistrationId" uuid,
    "SourceId" uuid,
    "SourceType" character varying(64),
    "Metadata" jsonb
);


--
-- Name: race_event_logs_Sequence_seq; Type: SEQUENCE; Schema: race_monitoring; Owner: -
--

ALTER TABLE race_monitoring.race_event_logs ALTER COLUMN "Sequence" ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME race_monitoring."race_event_logs_Sequence_seq"
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);


--
-- Name: rfid_readers; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.rfid_readers (
    "Id" uuid NOT NULL,
    "ReaderId" character varying(64) NOT NULL,
    "EventId" uuid NOT NULL,
    "DistanceId" uuid NOT NULL,
    "CheckpointId" uuid NOT NULL,
    "Status" character varying(32) NOT NULL,
    "PairingCodeHash" bytea,
    "ServiceKeyHash" bytea,
    "ExpiresAtUtc" timestamp with time zone NOT NULL,
    "PairedAtUtc" timestamp with time zone,
    "CreatedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: rfid_tag_assignments; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.rfid_tag_assignments (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "TagScheme" character varying(16) NOT NULL,
    "TagId" character varying(128) NOT NULL,
    "AssignedByUserId" uuid NOT NULL,
    "AssignedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: route_deviations; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.route_deviations (
    "Id" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "DetectedAtUtc" timestamp with time zone NOT NULL,
    "DistanceFromRoute" numeric(12,2) NOT NULL,
    "Severity" character varying(32) NOT NULL,
    "Status" character varying(32) NOT NULL,
    "ResolvedAtUtc" timestamp with time zone,
    "Notes" text,
    CONSTRAINT "CK_route_deviations_DistanceFromRoute" CHECK (("DistanceFromRoute" >= (0)::numeric))
);


--
-- Name: runner_locations; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.runner_locations (
    "Id" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "Latitude" double precision NOT NULL,
    "Longitude" double precision NOT NULL,
    "RecordedAtUtc" timestamp with time zone NOT NULL,
    "ReceivedAtUtc" timestamp with time zone NOT NULL
);


--
-- Name: runner_status_histories; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.runner_status_histories (
    "Id" uuid NOT NULL,
    "RegistrationId" uuid NOT NULL,
    "PreviousStatus" character varying(32),
    "NewStatus" character varying(32) NOT NULL,
    "ChangedAtUtc" timestamp with time zone NOT NULL,
    "ChangedBy" uuid,
    "Reason" text
);


--
-- Name: staff_incidents; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.staff_incidents (
    "Id" uuid NOT NULL,
    "EventId" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "Kind" character varying(32) NOT NULL,
    "StaffName" character varying(200) NOT NULL,
    "Role" character varying(100) NOT NULL,
    "ZoneName" character varying(500),
    "IncidentType" character varying(32),
    "Description" character varying(1000),
    "PhotoUrl" character varying(1000),
    "Latitude" double precision,
    "Longitude" double precision,
    "AccuracyMeters" double precision,
    "OccurredAtUtc" timestamp with time zone NOT NULL,
    "ReturnedAtUtc" timestamp with time zone,
    "CheckpointId" uuid,
    "DistanceId" uuid,
    "DnfAppliedAtUtc" timestamp with time zone,
    "DnfCount" integer
);


--
-- Name: supply_items; Type: TABLE; Schema: race_monitoring; Owner: -
--

CREATE TABLE race_monitoring.supply_items (
    "Id" uuid NOT NULL,
    "Name" character varying(200) NOT NULL,
    "Unit" character varying(30) NOT NULL,
    "Description" text,
    "IsActive" boolean DEFAULT true NOT NULL
);


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: audit; Owner: -
--

ALTER TABLE ONLY audit."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: audit_entries PK_audit_entries; Type: CONSTRAINT; Schema: audit; Owner: -
--

ALTER TABLE ONLY audit.audit_entries
    ADD CONSTRAINT "PK_audit_entries" PRIMARY KEY (id);


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: device; Owner: -
--

ALTER TABLE ONLY device."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: device_auth_requests PK_device_auth_requests; Type: CONSTRAINT; Schema: device; Owner: -
--

ALTER TABLE ONLY device.device_auth_requests
    ADD CONSTRAINT "PK_device_auth_requests" PRIMARY KEY ("Id");


--
-- Name: linked_devices PK_linked_devices; Type: CONSTRAINT; Schema: device; Owner: -
--

ALTER TABLE ONLY device.linked_devices
    ADD CONSTRAINT "PK_linked_devices" PRIMARY KEY ("Id");


--
-- Name: outbox_messages PK_outbox_messages; Type: CONSTRAINT; Schema: device; Owner: -
--

ALTER TABLE ONLY device.outbox_messages
    ADD CONSTRAINT "PK_outbox_messages" PRIMARY KEY ("Id");


--
-- Name: sos_alerts PK_sos_alerts; Type: CONSTRAINT; Schema: device; Owner: -
--

ALTER TABLE ONLY device.sos_alerts
    ADD CONSTRAINT "PK_sos_alerts" PRIMARY KEY ("Id");


--
-- Name: sos_locations PK_sos_locations; Type: CONSTRAINT; Schema: device; Owner: -
--

ALTER TABLE ONLY device.sos_locations
    ADD CONSTRAINT "PK_sos_locations" PRIMARY KEY ("Id");


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: event_checkpoints PK_event_checkpoints; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_checkpoints
    ADD CONSTRAINT "PK_event_checkpoints" PRIMARY KEY ("Id");


--
-- Name: event_complaints PK_event_complaints; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_complaints
    ADD CONSTRAINT "PK_event_complaints" PRIMARY KEY ("Id");


--
-- Name: event_distances PK_event_distances; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_distances
    ADD CONSTRAINT "PK_event_distances" PRIMARY KEY ("Id");


--
-- Name: event_documents PK_event_documents; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_documents
    ADD CONSTRAINT "PK_event_documents" PRIMARY KEY ("Id");


--
-- Name: event_prize_awards PK_event_prize_awards; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_prize_awards
    ADD CONSTRAINT "PK_event_prize_awards" PRIMARY KEY ("Id");


--
-- Name: event_prizes PK_event_prizes; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_prizes
    ADD CONSTRAINT "PK_event_prizes" PRIMARY KEY ("Id");


--
-- Name: event_registration_checkpoint_passages PK_event_registration_checkpoint_passages; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_registration_checkpoint_passages
    ADD CONSTRAINT "PK_event_registration_checkpoint_passages" PRIMARY KEY ("Id");


--
-- Name: event_registration_race_status_changes PK_event_registration_race_status_changes; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_registration_race_status_changes
    ADD CONSTRAINT "PK_event_registration_race_status_changes" PRIMARY KEY ("Id");


--
-- Name: event_registration_timeline PK_event_registration_timeline; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_registration_timeline
    ADD CONSTRAINT "PK_event_registration_timeline" PRIMARY KEY ("Id");


--
-- Name: event_registrations PK_event_registrations; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_registrations
    ADD CONSTRAINT "PK_event_registrations" PRIMARY KEY ("Id");


--
-- Name: event_reports PK_event_reports; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_reports
    ADD CONSTRAINT "PK_event_reports" PRIMARY KEY ("Id");


--
-- Name: event_staff_members PK_event_staff_members; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_staff_members
    ADD CONSTRAINT "PK_event_staff_members" PRIMARY KEY ("Id");


--
-- Name: event_supplies PK_event_supplies; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_supplies
    ADD CONSTRAINT "PK_event_supplies" PRIMARY KEY ("Id");


--
-- Name: event_suspension_appeals PK_event_suspension_appeals; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_suspension_appeals
    ADD CONSTRAINT "PK_event_suspension_appeals" PRIMARY KEY ("Id");


--
-- Name: event_suspensions PK_event_suspensions; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_suspensions
    ADD CONSTRAINT "PK_event_suspensions" PRIMARY KEY ("Id");


--
-- Name: notification_dispatches PK_notification_dispatches; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.notification_dispatches
    ADD CONSTRAINT "PK_notification_dispatches" PRIMARY KEY (id);


--
-- Name: organizer_staff PK_organizer_staff; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.organizer_staff
    ADD CONSTRAINT "PK_organizer_staff" PRIMARY KEY ("Id");


--
-- Name: package_capacity_options PK_package_capacity_options; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.package_capacity_options
    ADD CONSTRAINT "PK_package_capacity_options" PRIMARY KEY ("Id");


--
-- Name: package_duration_options PK_package_duration_options; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.package_duration_options
    ADD CONSTRAINT "PK_package_duration_options" PRIMARY KEY ("Id");


--
-- Name: package_purchases PK_package_purchases; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.package_purchases
    ADD CONSTRAINT "PK_package_purchases" PRIMARY KEY ("Id");


--
-- Name: prize_evidence PK_prize_evidence; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.prize_evidence
    ADD CONSTRAINT "PK_prize_evidence" PRIMARY KEY ("Id");


--
-- Name: prize_evidence_content PK_prize_evidence_content; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.prize_evidence_content
    ADD CONSTRAINT "PK_prize_evidence_content" PRIMARY KEY ("Id");


--
-- Name: promo_codes PK_promo_codes; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.promo_codes
    ADD CONSTRAINT "PK_promo_codes" PRIMARY KEY ("Id");


--
-- Name: race_events PK_race_events; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.race_events
    ADD CONSTRAINT "PK_race_events" PRIMARY KEY ("Id");


--
-- Name: registration_groups PK_registration_groups; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.registration_groups
    ADD CONSTRAINT "PK_registration_groups" PRIMARY KEY ("Id");


--
-- Name: simulation_checkpoint_exports PK_simulation_checkpoint_exports; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.simulation_checkpoint_exports
    ADD CONSTRAINT "PK_simulation_checkpoint_exports" PRIMARY KEY ("RunId", "CheckpointId");


--
-- Name: simulation_run_checkpoint_history PK_simulation_run_checkpoint_history; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.simulation_run_checkpoint_history
    ADD CONSTRAINT "PK_simulation_run_checkpoint_history" PRIMARY KEY ("Id");


--
-- Name: simulation_run_results PK_simulation_run_results; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.simulation_run_results
    ADD CONSTRAINT "PK_simulation_run_results" PRIMARY KEY ("Id");


--
-- Name: user_notifications PK_user_notifications; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.user_notifications
    ADD CONSTRAINT "PK_user_notifications" PRIMARY KEY (id);


--
-- Name: simulation_journal simulation_journal_Id_key; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.simulation_journal
    ADD CONSTRAINT "simulation_journal_Id_key" UNIQUE ("Id");


--
-- Name: simulation_journal simulation_journal_OperationId_key; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.simulation_journal
    ADD CONSTRAINT "simulation_journal_OperationId_key" UNIQUE ("OperationId");


--
-- Name: simulation_journal simulation_journal_pkey; Type: CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.simulation_journal
    ADD CONSTRAINT simulation_journal_pkey PRIMARY KEY ("Sequence");


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: finance; Owner: -
--

ALTER TABLE ONLY finance."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: event_ledgers PK_event_ledgers; Type: CONSTRAINT; Schema: finance; Owner: -
--

ALTER TABLE ONLY finance.event_ledgers
    ADD CONSTRAINT "PK_event_ledgers" PRIMARY KEY ("Id");


--
-- Name: organizer_bank_accounts PK_organizer_bank_accounts; Type: CONSTRAINT; Schema: finance; Owner: -
--

ALTER TABLE ONLY finance.organizer_bank_accounts
    ADD CONSTRAINT "PK_organizer_bank_accounts" PRIMARY KEY ("Id");


--
-- Name: payout_requests PK_payout_requests; Type: CONSTRAINT; Schema: finance; Owner: -
--

ALTER TABLE ONLY finance.payout_requests
    ADD CONSTRAINT "PK_payout_requests" PRIMARY KEY ("Id");


--
-- Name: platform_settings PK_platform_settings; Type: CONSTRAINT; Schema: finance; Owner: -
--

ALTER TABLE ONLY finance.platform_settings
    ADD CONSTRAINT "PK_platform_settings" PRIMARY KEY ("Id");


--
-- Name: refund_requests PK_refund_requests; Type: CONSTRAINT; Schema: finance; Owner: -
--

ALTER TABLE ONLY finance.refund_requests
    ADD CONSTRAINT "PK_refund_requests" PRIMARY KEY ("Id");


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: email_otps PK_email_otps; Type: CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.email_otps
    ADD CONSTRAINT "PK_email_otps" PRIMARY KEY (id);


--
-- Name: identity_photos PK_identity_photos; Type: CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.identity_photos
    ADD CONSTRAINT "PK_identity_photos" PRIMARY KEY (user_id);


--
-- Name: outbox_messages PK_outbox_messages; Type: CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.outbox_messages
    ADD CONSTRAINT "PK_outbox_messages" PRIMARY KEY (id);


--
-- Name: profiles PK_profiles; Type: CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.profiles
    ADD CONSTRAINT "PK_profiles" PRIMARY KEY (user_id);


--
-- Name: roles PK_roles; Type: CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.roles
    ADD CONSTRAINT "PK_roles" PRIMARY KEY (role_id);


--
-- Name: user_device_tokens PK_user_device_tokens; Type: CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.user_device_tokens
    ADD CONSTRAINT "PK_user_device_tokens" PRIMARY KEY (id);


--
-- Name: users PK_users; Type: CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.users
    ADD CONSTRAINT "PK_users" PRIMARY KEY (user_id);


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: map; Owner: -
--

ALTER TABLE ONLY map."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: outbox_messages PK_outbox_messages; Type: CONSTRAINT; Schema: map; Owner: -
--

ALTER TABLE ONLY map.outbox_messages
    ADD CONSTRAINT "PK_outbox_messages" PRIMARY KEY ("Id");


--
-- Name: race_courses PK_race_courses; Type: CONSTRAINT; Schema: map; Owner: -
--

ALTER TABLE ONLY map.race_courses
    ADD CONSTRAINT "PK_race_courses" PRIMARY KEY ("Id");


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: payment; Owner: -
--

ALTER TABLE ONLY payment."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: outbox_messages PK_outbox_messages; Type: CONSTRAINT; Schema: payment; Owner: -
--

ALTER TABLE ONLY payment.outbox_messages
    ADD CONSTRAINT "PK_outbox_messages" PRIMARY KEY ("Id");


--
-- Name: payment_transactions PK_payment_transactions; Type: CONSTRAINT; Schema: payment; Owner: -
--

ALTER TABLE ONLY payment.payment_transactions
    ADD CONSTRAINT "PK_payment_transactions" PRIMARY KEY ("Id");


--
-- Name: payments PK_payments; Type: CONSTRAINT; Schema: payment; Owner: -
--

ALTER TABLE ONLY payment.payments
    ADD CONSTRAINT "PK_payments" PRIMARY KEY ("Id");


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: photo; Owner: -
--

ALTER TABLE ONLY photo."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: ocr_configs PK_ocr_configs; Type: CONSTRAINT; Schema: photo; Owner: -
--

ALTER TABLE ONLY photo.ocr_configs
    ADD CONSTRAINT "PK_ocr_configs" PRIMARY KEY ("Id");


--
-- Name: photo_disputes PK_photo_disputes; Type: CONSTRAINT; Schema: photo; Owner: -
--

ALTER TABLE ONLY photo.photo_disputes
    ADD CONSTRAINT "PK_photo_disputes" PRIMARY KEY ("Id");


--
-- Name: photo_tags PK_photo_tags; Type: CONSTRAINT; Schema: photo; Owner: -
--

ALTER TABLE ONLY photo.photo_tags
    ADD CONSTRAINT "PK_photo_tags" PRIMARY KEY ("Id");


--
-- Name: photos PK_photos; Type: CONSTRAINT; Schema: photo; Owner: -
--

ALTER TABLE ONLY photo.photos
    ADD CONSTRAINT "PK_photos" PRIMARY KEY ("Id");


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: aid_station_inventories PK_aid_station_inventories; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.aid_station_inventories
    ADD CONSTRAINT "PK_aid_station_inventories" PRIMARY KEY ("Id");


--
-- Name: aid_station_supply_transactions PK_aid_station_supply_transactions; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.aid_station_supply_transactions
    ADD CONSTRAINT "PK_aid_station_supply_transactions" PRIMARY KEY ("Id");


--
-- Name: aid_stations PK_aid_stations; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.aid_stations
    ADD CONSTRAINT "PK_aid_stations" PRIMARY KEY ("Id");


--
-- Name: broom_wagon_checkpoint_logs PK_broom_wagon_checkpoint_logs; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.broom_wagon_checkpoint_logs
    ADD CONSTRAINT "PK_broom_wagon_checkpoint_logs" PRIMARY KEY ("Id");


--
-- Name: broom_wagons PK_broom_wagons; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.broom_wagons
    ADD CONSTRAINT "PK_broom_wagons" PRIMARY KEY ("Id");


--
-- Name: checkpoint_scans PK_checkpoint_scans; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.checkpoint_scans
    ADD CONSTRAINT "PK_checkpoint_scans" PRIMARY KEY ("Id");


--
-- Name: contingency_incidents PK_contingency_incidents; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.contingency_incidents
    ADD CONSTRAINT "PK_contingency_incidents" PRIMARY KEY ("Id");


--
-- Name: contingency_plans PK_contingency_plans; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.contingency_plans
    ADD CONSTRAINT "PK_contingency_plans" PRIMARY KEY ("Id");


--
-- Name: cutoff_warnings PK_cutoff_warnings; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.cutoff_warnings
    ADD CONSTRAINT "PK_cutoff_warnings" PRIMARY KEY ("Id");


--
-- Name: emergency_assignments PK_emergency_assignments; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.emergency_assignments
    ADD CONSTRAINT "PK_emergency_assignments" PRIMARY KEY ("Id");


--
-- Name: emergency_decisions PK_emergency_decisions; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.emergency_decisions
    ADD CONSTRAINT "PK_emergency_decisions" PRIMARY KEY ("Id");


--
-- Name: emergency_resources PK_emergency_resources; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.emergency_resources
    ADD CONSTRAINT "PK_emergency_resources" PRIMARY KEY ("Id");


--
-- Name: emergency_responses PK_emergency_responses; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.emergency_responses
    ADD CONSTRAINT "PK_emergency_responses" PRIMARY KEY ("Id");


--
-- Name: ops_notifications PK_ops_notifications; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.ops_notifications
    ADD CONSTRAINT "PK_ops_notifications" PRIMARY KEY ("Id");


--
-- Name: race_event_logs PK_race_event_logs; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.race_event_logs
    ADD CONSTRAINT "PK_race_event_logs" PRIMARY KEY ("Id");


--
-- Name: rfid_readers PK_rfid_readers; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.rfid_readers
    ADD CONSTRAINT "PK_rfid_readers" PRIMARY KEY ("Id");


--
-- Name: rfid_tag_assignments PK_rfid_tag_assignments; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.rfid_tag_assignments
    ADD CONSTRAINT "PK_rfid_tag_assignments" PRIMARY KEY ("Id");


--
-- Name: route_deviations PK_route_deviations; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.route_deviations
    ADD CONSTRAINT "PK_route_deviations" PRIMARY KEY ("Id");


--
-- Name: runner_locations PK_runner_locations; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.runner_locations
    ADD CONSTRAINT "PK_runner_locations" PRIMARY KEY ("Id");


--
-- Name: runner_status_histories PK_runner_status_histories; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.runner_status_histories
    ADD CONSTRAINT "PK_runner_status_histories" PRIMARY KEY ("Id");


--
-- Name: staff_incidents PK_staff_incidents; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.staff_incidents
    ADD CONSTRAINT "PK_staff_incidents" PRIMARY KEY ("Id");


--
-- Name: supply_items PK_supply_items; Type: CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.supply_items
    ADD CONSTRAINT "PK_supply_items" PRIMARY KEY ("Id");


--
-- Name: IX_audit_entries_action; Type: INDEX; Schema: audit; Owner: -
--

CREATE INDEX "IX_audit_entries_action" ON audit.audit_entries USING btree (action);


--
-- Name: IX_audit_entries_occurred_on_utc; Type: INDEX; Schema: audit; Owner: -
--

CREATE INDEX "IX_audit_entries_occurred_on_utc" ON audit.audit_entries USING btree (occurred_on_utc);


--
-- Name: IX_device_auth_requests_DeviceCodeHash; Type: INDEX; Schema: device; Owner: -
--

CREATE INDEX "IX_device_auth_requests_DeviceCodeHash" ON device.device_auth_requests USING btree ("DeviceCodeHash");


--
-- Name: IX_device_auth_requests_UserCode; Type: INDEX; Schema: device; Owner: -
--

CREATE INDEX "IX_device_auth_requests_UserCode" ON device.device_auth_requests USING btree ("UserCode");


--
-- Name: IX_linked_devices_RunnerUserId; Type: INDEX; Schema: device; Owner: -
--

CREATE INDEX "IX_linked_devices_RunnerUserId" ON device.linked_devices USING btree ("RunnerUserId");


--
-- Name: IX_outbox_messages_CreatedOnUtc; Type: INDEX; Schema: device; Owner: -
--

CREATE INDEX "IX_outbox_messages_CreatedOnUtc" ON device.outbox_messages USING btree ("CreatedOnUtc");


--
-- Name: IX_outbox_messages_ProcessedOnUtc; Type: INDEX; Schema: device; Owner: -
--

CREATE INDEX "IX_outbox_messages_ProcessedOnUtc" ON device.outbox_messages USING btree ("ProcessedOnUtc");


--
-- Name: IX_sos_alerts_EventId; Type: INDEX; Schema: device; Owner: -
--

CREATE INDEX "IX_sos_alerts_EventId" ON device.sos_alerts USING btree ("EventId");


--
-- Name: IX_sos_alerts_RunnerUserId; Type: INDEX; Schema: device; Owner: -
--

CREATE INDEX "IX_sos_alerts_RunnerUserId" ON device.sos_alerts USING btree ("RunnerUserId");


--
-- Name: IX_sos_locations_SosAlertId; Type: INDEX; Schema: device; Owner: -
--

CREATE INDEX "IX_sos_locations_SosAlertId" ON device.sos_locations USING btree ("SosAlertId");


--
-- Name: IX_event_checkpoints_DistanceId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_checkpoints_DistanceId" ON event.event_checkpoints USING btree ("DistanceId");


--
-- Name: IX_event_complaints_Category; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_complaints_Category" ON event.event_complaints USING btree ("Category");


--
-- Name: IX_event_complaints_EventId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_complaints_EventId" ON event.event_complaints USING btree ("EventId");


--
-- Name: IX_event_complaints_UserId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_complaints_UserId" ON event.event_complaints USING btree ("UserId");


--
-- Name: IX_event_distances_EventId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_distances_EventId" ON event.event_distances USING btree ("EventId");


--
-- Name: IX_event_documents_EventId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_documents_EventId" ON event.event_documents USING btree ("EventId");


--
-- Name: IX_event_prize_awards_DistanceId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_prize_awards_DistanceId" ON event.event_prize_awards USING btree ("DistanceId");


--
-- Name: IX_event_prize_awards_EventId_Status; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_prize_awards_EventId_Status" ON event.event_prize_awards USING btree ("EventId", "Status");


--
-- Name: IX_event_prize_awards_PrizeId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_prize_awards_PrizeId" ON event.event_prize_awards USING btree ("PrizeId");


--
-- Name: IX_event_prize_awards_RegistrationId; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_event_prize_awards_RegistrationId" ON event.event_prize_awards USING btree ("RegistrationId");


--
-- Name: IX_event_prizes_DistanceId_Gender_Rank; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_event_prizes_DistanceId_Gender_Rank" ON event.event_prizes USING btree ("DistanceId", "Gender", "Rank");


--
-- Name: IX_event_prizes_EventId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_prizes_EventId" ON event.event_prizes USING btree ("EventId");


--
-- Name: IX_event_registration_checkpoint_passages_DistanceId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registration_checkpoint_passages_DistanceId" ON event.event_registration_checkpoint_passages USING btree ("DistanceId");


--
-- Name: IX_event_registration_checkpoint_passages_EventId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registration_checkpoint_passages_EventId" ON event.event_registration_checkpoint_passages USING btree ("EventId");


--
-- Name: IX_event_registration_checkpoint_passages_RegistrationId_Checkp; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_event_registration_checkpoint_passages_RegistrationId_Checkp" ON event.event_registration_checkpoint_passages USING btree ("RegistrationId", "CheckpointId");


--
-- Name: IX_event_registration_race_status_changes_RegistrationId_Chang~; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registration_race_status_changes_RegistrationId_Chang~" ON event.event_registration_race_status_changes USING btree ("RegistrationId", "ChangedAtUtc");


--
-- Name: IX_event_registration_timeline_EventId_Step; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registration_timeline_EventId_Step" ON event.event_registration_timeline USING btree ("EventId", "Step");


--
-- Name: IX_event_registration_timeline_RegistrationId_OccurredAtUtc; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registration_timeline_RegistrationId_OccurredAtUtc" ON event.event_registration_timeline USING btree ("RegistrationId", "OccurredAtUtc");


--
-- Name: IX_event_registrations_ClaimQueuedAtUtc; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registrations_ClaimQueuedAtUtc" ON event.event_registrations USING btree ("ClaimQueuedAtUtc") WHERE (("ClaimQueuedAtUtc" IS NOT NULL) AND ("ClaimSentAtUtc" IS NULL));


--
-- Name: IX_event_registrations_EventId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registrations_EventId" ON event.event_registrations USING btree ("EventId");


--
-- Name: IX_event_registrations_EventId_DistanceId_UserId; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_event_registrations_EventId_DistanceId_UserId" ON event.event_registrations USING btree ("EventId", "DistanceId", "UserId") WHERE ((("Status")::text <> ALL ((ARRAY['Rejected'::character varying, 'Cancelled'::character varying])::text[])) AND ("IsProxy" = false));


--
-- Name: IX_event_registrations_EventId_IdNumberNormalized; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registrations_EventId_IdNumberNormalized" ON event.event_registrations USING btree ("EventId", "IdNumberNormalized");


--
-- Name: IX_event_registrations_EventId_ParticipantUserId; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_event_registrations_EventId_ParticipantUserId" ON event.event_registrations USING btree ("EventId", "ParticipantUserId") WHERE ((("Status")::text <> ALL ((ARRAY['Rejected'::character varying, 'Cancelled'::character varying])::text[])) AND ("ParticipantUserId" IS NOT NULL));


--
-- Name: IX_event_registrations_EventId_RecipientEmailNormalized; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_event_registrations_EventId_RecipientEmailNormalized" ON event.event_registrations USING btree ("EventId", "RecipientEmailNormalized") WHERE ((("Status")::text <> ALL ((ARRAY['Rejected'::character varying, 'Cancelled'::character varying])::text[])) AND ("RecipientEmailNormalized" IS NOT NULL));


--
-- Name: IX_event_registrations_GroupId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registrations_GroupId" ON event.event_registrations USING btree ("GroupId");


--
-- Name: IX_event_registrations_KitPhotoExpiresAtUtc; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registrations_KitPhotoExpiresAtUtc" ON event.event_registrations USING btree ("KitPhotoExpiresAtUtc");


--
-- Name: IX_event_registrations_KitSupportPhotoExpiresAtUtc; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registrations_KitSupportPhotoExpiresAtUtc" ON event.event_registrations USING btree ("KitSupportPhotoExpiresAtUtc");


--
-- Name: IX_event_registrations_Status_SlotHeldUntilUtc; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_registrations_Status_SlotHeldUntilUtc" ON event.event_registrations USING btree ("Status", "SlotHeldUntilUtc");


--
-- Name: IX_event_reports_EventId_ReporterUserId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_reports_EventId_ReporterUserId" ON event.event_reports USING btree ("EventId", "ReporterUserId");


--
-- Name: IX_event_reports_Status_CreatedAtUtc; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_reports_Status_CreatedAtUtc" ON event.event_reports USING btree ("Status", "CreatedAtUtc");


--
-- Name: IX_event_staff_members_EventId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_staff_members_EventId" ON event.event_staff_members USING btree ("EventId");


--
-- Name: IX_event_staff_members_EventId_DistanceId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_staff_members_EventId_DistanceId" ON event.event_staff_members USING btree ("EventId", "DistanceId");


--
-- Name: IX_event_staff_members_EventId_OrganizerStaffId; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_event_staff_members_EventId_OrganizerStaffId" ON event.event_staff_members USING btree ("EventId", "OrganizerStaffId") WHERE (("Status")::text <> 'Revoked'::text);


--
-- Name: IX_event_staff_members_OrganizerStaffId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_staff_members_OrganizerStaffId" ON event.event_staff_members USING btree ("OrganizerStaffId");


--
-- Name: IX_event_staff_members_UserId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_staff_members_UserId" ON event.event_staff_members USING btree ("UserId");


--
-- Name: IX_event_supplies_EventId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_supplies_EventId" ON event.event_supplies USING btree ("EventId");


--
-- Name: IX_event_suspension_appeals_EventId_SubmittedAtUtc; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_suspension_appeals_EventId_SubmittedAtUtc" ON event.event_suspension_appeals USING btree ("EventId", "SubmittedAtUtc");


--
-- Name: IX_event_suspension_appeals_pending; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_event_suspension_appeals_pending" ON event.event_suspension_appeals USING btree ("SuspensionId") WHERE (("Status")::text = 'Pending'::text);


--
-- Name: IX_event_suspensions_EventId_Status; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_event_suspensions_EventId_Status" ON event.event_suspensions USING btree ("EventId", "Status");


--
-- Name: IX_notification_dispatches_dispatch_key; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_notification_dispatches_dispatch_key" ON event.notification_dispatches USING btree (dispatch_key);


--
-- Name: IX_notification_dispatches_event_id; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_notification_dispatches_event_id" ON event.notification_dispatches USING btree (event_id);


--
-- Name: IX_notification_dispatches_user_id; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_notification_dispatches_user_id" ON event.notification_dispatches USING btree (user_id);


--
-- Name: IX_organizer_staff_Email; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_organizer_staff_Email" ON event.organizer_staff USING btree ("Email") WHERE (("Status")::text <> 'Removed'::text);


--
-- Name: IX_organizer_staff_OrganizerUserId_Status; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_organizer_staff_OrganizerUserId_Status" ON event.organizer_staff USING btree ("OrganizerUserId", "Status");


--
-- Name: IX_organizer_staff_UserId; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_organizer_staff_UserId" ON event.organizer_staff USING btree ("UserId") WHERE (("UserId" IS NOT NULL) AND (("Status")::text <> 'Removed'::text));


--
-- Name: IX_package_capacity_options_MaxParticipants; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_package_capacity_options_MaxParticipants" ON event.package_capacity_options USING btree ("MaxParticipants");


--
-- Name: IX_package_duration_options_Months; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_package_duration_options_Months" ON event.package_duration_options USING btree ("Months");


--
-- Name: IX_package_purchases_OrganizerUserId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_package_purchases_OrganizerUserId" ON event.package_purchases USING btree ("OrganizerUserId");


--
-- Name: IX_prize_evidence_AwardId_Attempt; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_prize_evidence_AwardId_Attempt" ON event.prize_evidence USING btree ("AwardId", "Attempt");


--
-- Name: IX_prize_evidence_FileUrl; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_prize_evidence_FileUrl" ON event.prize_evidence USING btree ("FileUrl");


--
-- Name: IX_promo_codes_Code; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "IX_promo_codes_Code" ON event.promo_codes USING btree ("Code");


--
-- Name: IX_race_events_EventDate; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_race_events_EventDate" ON event.race_events USING btree ("EventDate");


--
-- Name: IX_race_events_OrganizerUserId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_race_events_OrganizerUserId" ON event.race_events USING btree ("OrganizerUserId");


--
-- Name: IX_race_events_Status; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_race_events_Status" ON event.race_events USING btree ("Status");


--
-- Name: IX_registration_groups_OwnerUserId_EventId; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_registration_groups_OwnerUserId_EventId" ON event.registration_groups USING btree ("OwnerUserId", "EventId");


--
-- Name: IX_simulation_checkpoint_exports_Event_Distance; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_simulation_checkpoint_exports_Event_Distance" ON event.simulation_checkpoint_exports USING btree ("EventId", "DistanceId", "SubmittedAtUtc" DESC);


--
-- Name: IX_simulation_journal_run; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_simulation_journal_run" ON event.simulation_journal USING btree ("RunId", "CheckpointId", "Sequence" DESC);


--
-- Name: IX_simulation_journal_scope; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_simulation_journal_scope" ON event.simulation_journal USING btree ("EventId", "DistanceId", "CheckpointId", "Sequence" DESC);


--
-- Name: IX_simulation_run_results_evt_dist_cmt; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_simulation_run_results_evt_dist_cmt" ON event.simulation_run_results USING btree ("EventId", "DistanceId", "CommittedAtUtc" DESC);


--
-- Name: IX_simulation_run_results_reg_committed; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_simulation_run_results_reg_committed" ON event.simulation_run_results USING btree ("RegistrationId", "CommittedAtUtc" DESC);


--
-- Name: IX_user_notifications_user_id_created_at_utc; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_user_notifications_user_id_created_at_utc" ON event.user_notifications USING btree (user_id, created_at_utc);


--
-- Name: IX_user_notifications_user_id_is_read; Type: INDEX; Schema: event; Owner: -
--

CREATE INDEX "IX_user_notifications_user_id_is_read" ON event.user_notifications USING btree (user_id, is_read);


--
-- Name: UX_event_registrations_claim_id; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "UX_event_registrations_claim_id" ON event.event_registrations USING btree ("EventId", "IdNumberNormalized") WHERE ((("Status")::text <> ALL ((ARRAY['Rejected'::character varying, 'Cancelled'::character varying])::text[])) AND ("RecipientEmailNormalized" IS NOT NULL) AND ("IdNumberNormalized" IS NOT NULL));


--
-- Name: UX_sim_run_cp_hist_result_extid; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "UX_sim_run_cp_hist_result_extid" ON event.simulation_run_checkpoint_history USING btree ("SimulationRunResultId", "CheckpointExternalId");


--
-- Name: UX_sim_run_cp_hist_result_seq; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "UX_sim_run_cp_hist_result_seq" ON event.simulation_run_checkpoint_history USING btree ("SimulationRunResultId", "Sequence");


--
-- Name: UX_simulation_run_results_active_reg; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "UX_simulation_run_results_active_reg" ON event.simulation_run_results USING btree ("RegistrationId") WHERE (("Status")::text = 'Active'::text);


--
-- Name: UX_simulation_run_results_run_reg; Type: INDEX; Schema: event; Owner: -
--

CREATE UNIQUE INDEX "UX_simulation_run_results_run_reg" ON event.simulation_run_results USING btree ("RunId", "RegistrationId");


--
-- Name: IX_event_ledgers_EventId; Type: INDEX; Schema: finance; Owner: -
--

CREATE UNIQUE INDEX "IX_event_ledgers_EventId" ON finance.event_ledgers USING btree ("EventId");


--
-- Name: IX_event_ledgers_OrganizerUserId; Type: INDEX; Schema: finance; Owner: -
--

CREATE INDEX "IX_event_ledgers_OrganizerUserId" ON finance.event_ledgers USING btree ("OrganizerUserId");


--
-- Name: IX_organizer_bank_accounts_OrganizerUserId; Type: INDEX; Schema: finance; Owner: -
--

CREATE UNIQUE INDEX "IX_organizer_bank_accounts_OrganizerUserId" ON finance.organizer_bank_accounts USING btree ("OrganizerUserId");


--
-- Name: IX_payout_requests_EventId; Type: INDEX; Schema: finance; Owner: -
--

CREATE INDEX "IX_payout_requests_EventId" ON finance.payout_requests USING btree ("EventId");


--
-- Name: IX_payout_requests_OrganizerUserId; Type: INDEX; Schema: finance; Owner: -
--

CREATE INDEX "IX_payout_requests_OrganizerUserId" ON finance.payout_requests USING btree ("OrganizerUserId");


--
-- Name: IX_payout_requests_Status; Type: INDEX; Schema: finance; Owner: -
--

CREATE INDEX "IX_payout_requests_Status" ON finance.payout_requests USING btree ("Status");


--
-- Name: IX_refund_requests_EventId; Type: INDEX; Schema: finance; Owner: -
--

CREATE INDEX "IX_refund_requests_EventId" ON finance.refund_requests USING btree ("EventId");


--
-- Name: IX_refund_requests_IsSystemErrorClaim_Status; Type: INDEX; Schema: finance; Owner: -
--

CREATE INDEX "IX_refund_requests_IsSystemErrorClaim_Status" ON finance.refund_requests USING btree ("IsSystemErrorClaim", "Status");


--
-- Name: IX_refund_requests_PaymentId; Type: INDEX; Schema: finance; Owner: -
--

CREATE INDEX "IX_refund_requests_PaymentId" ON finance.refund_requests USING btree ("PaymentId");


--
-- Name: IX_refund_requests_UserId; Type: INDEX; Schema: finance; Owner: -
--

CREATE INDEX "IX_refund_requests_UserId" ON finance.refund_requests USING btree ("UserId");


--
-- Name: IX_email_otps_email_purpose_created_on_utc; Type: INDEX; Schema: iam; Owner: -
--

CREATE INDEX "IX_email_otps_email_purpose_created_on_utc" ON iam.email_otps USING btree (email, purpose, created_on_utc);


--
-- Name: IX_outbox_messages_created_on_utc; Type: INDEX; Schema: iam; Owner: -
--

CREATE INDEX "IX_outbox_messages_created_on_utc" ON iam.outbox_messages USING btree (created_on_utc);


--
-- Name: IX_outbox_messages_processed_on_utc; Type: INDEX; Schema: iam; Owner: -
--

CREATE INDEX "IX_outbox_messages_processed_on_utc" ON iam.outbox_messages USING btree (processed_on_utc);


--
-- Name: IX_roles_role_name; Type: INDEX; Schema: iam; Owner: -
--

CREATE UNIQUE INDEX "IX_roles_role_name" ON iam.roles USING btree (role_name);


--
-- Name: IX_user_device_tokens_token; Type: INDEX; Schema: iam; Owner: -
--

CREATE UNIQUE INDEX "IX_user_device_tokens_token" ON iam.user_device_tokens USING btree (token);


--
-- Name: IX_user_device_tokens_user_id; Type: INDEX; Schema: iam; Owner: -
--

CREATE INDEX "IX_user_device_tokens_user_id" ON iam.user_device_tokens USING btree (user_id);


--
-- Name: IX_users_email; Type: INDEX; Schema: iam; Owner: -
--

CREATE UNIQUE INDEX "IX_users_email" ON iam.users USING btree (email);


--
-- Name: IX_users_role_id; Type: INDEX; Schema: iam; Owner: -
--

CREATE INDEX "IX_users_role_id" ON iam.users USING btree (role_id);


--
-- Name: IX_users_username; Type: INDEX; Schema: iam; Owner: -
--

CREATE UNIQUE INDEX "IX_users_username" ON iam.users USING btree (username);


--
-- Name: IX_outbox_messages_CreatedOnUtc; Type: INDEX; Schema: map; Owner: -
--

CREATE INDEX "IX_outbox_messages_CreatedOnUtc" ON map.outbox_messages USING btree ("CreatedOnUtc");


--
-- Name: IX_outbox_messages_ProcessedOnUtc; Type: INDEX; Schema: map; Owner: -
--

CREATE INDEX "IX_outbox_messages_ProcessedOnUtc" ON map.outbox_messages USING btree ("ProcessedOnUtc");


--
-- Name: IX_race_courses_EventId; Type: INDEX; Schema: map; Owner: -
--

CREATE INDEX "IX_race_courses_EventId" ON map.race_courses USING btree ("EventId");


--
-- Name: IX_race_courses_EventId_DistanceId; Type: INDEX; Schema: map; Owner: -
--

CREATE UNIQUE INDEX "IX_race_courses_EventId_DistanceId" ON map.race_courses USING btree ("EventId", "DistanceId");


--
-- Name: IX_outbox_messages_CreatedOnUtc; Type: INDEX; Schema: payment; Owner: -
--

CREATE INDEX "IX_outbox_messages_CreatedOnUtc" ON payment.outbox_messages USING btree ("CreatedOnUtc");


--
-- Name: IX_outbox_messages_ProcessedOnUtc; Type: INDEX; Schema: payment; Owner: -
--

CREATE INDEX "IX_outbox_messages_ProcessedOnUtc" ON payment.outbox_messages USING btree ("ProcessedOnUtc");


--
-- Name: IX_payment_transactions_PaymentId; Type: INDEX; Schema: payment; Owner: -
--

CREATE INDEX "IX_payment_transactions_PaymentId" ON payment.payment_transactions USING btree ("PaymentId");


--
-- Name: IX_payment_transactions_TransactionCode; Type: INDEX; Schema: payment; Owner: -
--

CREATE UNIQUE INDEX "IX_payment_transactions_TransactionCode" ON payment.payment_transactions USING btree ("TransactionCode");


--
-- Name: IX_payments_OrderCode; Type: INDEX; Schema: payment; Owner: -
--

CREATE UNIQUE INDEX "IX_payments_OrderCode" ON payment.payments USING btree ("OrderCode");


--
-- Name: IX_payments_ParentPaymentId; Type: INDEX; Schema: payment; Owner: -
--

CREATE INDEX "IX_payments_ParentPaymentId" ON payment.payments USING btree ("ParentPaymentId");


--
-- Name: IX_payments_ReferenceId; Type: INDEX; Schema: payment; Owner: -
--

CREATE INDEX "IX_payments_ReferenceId" ON payment.payments USING btree ("ReferenceId");


--
-- Name: IX_payments_RegistrationId; Type: INDEX; Schema: payment; Owner: -
--

CREATE INDEX "IX_payments_RegistrationId" ON payment.payments USING btree ("RegistrationId");


--
-- Name: IX_payments_UserId; Type: INDEX; Schema: payment; Owner: -
--

CREATE INDEX "IX_payments_UserId" ON payment.payments USING btree ("UserId");


--
-- Name: UX_payments_group_pending_reference; Type: INDEX; Schema: payment; Owner: -
--

CREATE UNIQUE INDEX "UX_payments_group_pending_reference" ON payment.payments USING btree ("ReferenceId") WHERE ((("Purpose")::text = 'RegistrationGroup'::text) AND (("Status")::text = 'Pending'::text) AND ("ParentPaymentId" IS NULL));


--
-- Name: IX_photo_disputes_EventId_Status; Type: INDEX; Schema: photo; Owner: -
--

CREATE INDEX "IX_photo_disputes_EventId_Status" ON photo.photo_disputes USING btree ("EventId", "Status");


--
-- Name: IX_photo_disputes_ReporterUserId; Type: INDEX; Schema: photo; Owner: -
--

CREATE INDEX "IX_photo_disputes_ReporterUserId" ON photo.photo_disputes USING btree ("ReporterUserId");


--
-- Name: IX_photo_tags_BibNormalized_PhotoId; Type: INDEX; Schema: photo; Owner: -
--

CREATE INDEX "IX_photo_tags_BibNormalized_PhotoId" ON photo.photo_tags USING btree ("BibNormalized", "PhotoId");


--
-- Name: IX_photo_tags_PhotoId; Type: INDEX; Schema: photo; Owner: -
--

CREATE INDEX "IX_photo_tags_PhotoId" ON photo.photo_tags USING btree ("PhotoId");


--
-- Name: IX_photos_EventId_ContentSha256; Type: INDEX; Schema: photo; Owner: -
--

CREATE INDEX "IX_photos_EventId_ContentSha256" ON photo.photos USING btree ("EventId", "ContentSha256");


--
-- Name: IX_photos_EventId_IsPublished_Status; Type: INDEX; Schema: photo; Owner: -
--

CREATE INDEX "IX_photos_EventId_IsPublished_Status" ON photo.photos USING btree ("EventId", "IsPublished", "Status");


--
-- Name: IX_photos_EventId_Status; Type: INDEX; Schema: photo; Owner: -
--

CREATE INDEX "IX_photos_EventId_Status" ON photo.photos USING btree ("EventId", "Status");


--
-- Name: IX_aid_station_inventories_AidStationId_SupplyItemId; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_aid_station_inventories_AidStationId_SupplyItemId" ON race_monitoring.aid_station_inventories USING btree ("AidStationId", "SupplyItemId");


--
-- Name: IX_aid_station_inventories_SupplyItemId; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_aid_station_inventories_SupplyItemId" ON race_monitoring.aid_station_inventories USING btree ("SupplyItemId");


--
-- Name: IX_aid_stations_CheckpointId; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_aid_stations_CheckpointId" ON race_monitoring.aid_stations USING btree ("CheckpointId");


--
-- Name: IX_aid_stations_EventId; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_aid_stations_EventId" ON race_monitoring.aid_stations USING btree ("EventId");


--
-- Name: IX_aid_supply_tx_InventoryId_OccurredAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_aid_supply_tx_InventoryId_OccurredAtUtc" ON race_monitoring.aid_station_supply_transactions USING btree ("AidStationInventoryId", "OccurredAtUtc");


--
-- Name: IX_broom_wagon_checkpoint_logs_BroomWagonId_RecordedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_broom_wagon_checkpoint_logs_BroomWagonId_RecordedAtUtc" ON race_monitoring.broom_wagon_checkpoint_logs USING btree ("BroomWagonId", "RecordedAtUtc");


--
-- Name: IX_broom_wagon_checkpoint_logs_CheckpointId_RecordedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_broom_wagon_checkpoint_logs_CheckpointId_RecordedAtUtc" ON race_monitoring.broom_wagon_checkpoint_logs USING btree ("CheckpointId", "RecordedAtUtc");


--
-- Name: IX_broom_wagons_EventId_VehicleCode; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_broom_wagons_EventId_VehicleCode" ON race_monitoring.broom_wagons USING btree ("EventId", "VehicleCode");


--
-- Name: IX_checkpoint_scans_CheckpointId_ScannedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_checkpoint_scans_CheckpointId_ScannedAtUtc" ON race_monitoring.checkpoint_scans USING btree ("CheckpointId", "ScannedAtUtc");


--
-- Name: IX_contingency_incidents_ContingencyPlanId; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_contingency_incidents_ContingencyPlanId" ON race_monitoring.contingency_incidents USING btree ("ContingencyPlanId");


--
-- Name: IX_contingency_incidents_EventId_DetectedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_contingency_incidents_EventId_DetectedAtUtc" ON race_monitoring.contingency_incidents USING btree ("EventId", "DetectedAtUtc");


--
-- Name: IX_contingency_plans_EventId_Status; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_contingency_plans_EventId_Status" ON race_monitoring.contingency_plans USING btree ("EventId", "Status");


--
-- Name: IX_cutoff_warnings_EventId_Status_DetectedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_cutoff_warnings_EventId_Status_DetectedAtUtc" ON race_monitoring.cutoff_warnings USING btree ("EventId", "Status", "DetectedAtUtc");


--
-- Name: IX_cutoff_warnings_RegistrationId_CheckpointId; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_cutoff_warnings_RegistrationId_CheckpointId" ON race_monitoring.cutoff_warnings USING btree ("RegistrationId", "CheckpointId");


--
-- Name: IX_cutoff_warnings_RegistrationId_Status; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_cutoff_warnings_RegistrationId_Status" ON race_monitoring.cutoff_warnings USING btree ("RegistrationId", "Status");


--
-- Name: IX_emergency_assignments_EmergencyResourceId_AssignedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_emergency_assignments_EmergencyResourceId_AssignedAtUtc" ON race_monitoring.emergency_assignments USING btree ("EmergencyResourceId", "AssignedAtUtc");


--
-- Name: IX_emergency_assignments_EmergencyResponseId_AssignedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_emergency_assignments_EmergencyResponseId_AssignedAtUtc" ON race_monitoring.emergency_assignments USING btree ("EmergencyResponseId", "AssignedAtUtc");


--
-- Name: IX_emergency_assignments_ResponseId_ResourceId; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_emergency_assignments_ResponseId_ResourceId" ON race_monitoring.emergency_assignments USING btree ("EmergencyResponseId", "EmergencyResourceId");


--
-- Name: IX_emergency_decisions_ContingencyIncidentId_DecidedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_emergency_decisions_ContingencyIncidentId_DecidedAtUtc" ON race_monitoring.emergency_decisions USING btree ("ContingencyIncidentId", "DecidedAtUtc");


--
-- Name: IX_emergency_resources_EventId_ResourceCode; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_emergency_resources_EventId_ResourceCode" ON race_monitoring.emergency_resources USING btree ("EventId", "ResourceCode") WHERE ("EventId" IS NOT NULL);


--
-- Name: IX_emergency_resources_ResourceCode_NoEvent; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_emergency_resources_ResourceCode_NoEvent" ON race_monitoring.emergency_resources USING btree ("ResourceCode") WHERE ("EventId" IS NULL);


--
-- Name: IX_emergency_resources_Status; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_emergency_resources_Status" ON race_monitoring.emergency_resources USING btree ("Status");


--
-- Name: IX_emergency_responses_SourceSosAlertId; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_emergency_responses_SourceSosAlertId" ON race_monitoring.emergency_responses USING btree ("SourceSosAlertId");


--
-- Name: IX_emergency_responses_Status_Priority; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_emergency_responses_Status_Priority" ON race_monitoring.emergency_responses USING btree ("Status", "Priority");


--
-- Name: IX_ops_notifications_EventId_OccurredAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_ops_notifications_EventId_OccurredAtUtc" ON race_monitoring.ops_notifications USING btree ("EventId", "OccurredAtUtc" DESC);


--
-- Name: IX_race_event_logs_EventId_BibNumber; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_race_event_logs_EventId_BibNumber" ON race_monitoring.race_event_logs USING btree ("EventId", "BibNumber") WHERE ("BibNumber" IS NOT NULL);


--
-- Name: IX_race_event_logs_EventId_Distance_Sequence; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_race_event_logs_EventId_Distance_Sequence" ON race_monitoring.race_event_logs USING btree ("EventId", "EventDistanceId", "Sequence");


--
-- Name: IX_race_event_logs_EventId_OccurredAtUtc_Sequence; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_race_event_logs_EventId_OccurredAtUtc_Sequence" ON race_monitoring.race_event_logs USING btree ("EventId", "OccurredAtUtc", "Sequence");


--
-- Name: IX_race_event_logs_EventId_Sequence; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_race_event_logs_EventId_Sequence" ON race_monitoring.race_event_logs USING btree ("EventId", "Sequence");


--
-- Name: IX_race_event_logs_RaceStarted_Distance; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_race_event_logs_RaceStarted_Distance" ON race_monitoring.race_event_logs USING btree ("EventId", "EventDistanceId") WHERE (("EventType")::text = 'RaceStarted'::text);


--
-- Name: IX_race_event_logs_Source; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_race_event_logs_Source" ON race_monitoring.race_event_logs USING btree ("SourceType", "SourceId") WHERE ("SourceId" IS NOT NULL);


--
-- Name: IX_rfid_readers_EventId; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_rfid_readers_EventId" ON race_monitoring.rfid_readers USING btree ("EventId");


--
-- Name: IX_rfid_readers_PairingCodeHash; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_rfid_readers_PairingCodeHash" ON race_monitoring.rfid_readers USING btree ("PairingCodeHash") WHERE ("PairingCodeHash" IS NOT NULL);


--
-- Name: IX_rfid_readers_ReaderId; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_rfid_readers_ReaderId" ON race_monitoring.rfid_readers USING btree ("ReaderId");


--
-- Name: IX_rfid_tag_assignments_Event_Registration; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_rfid_tag_assignments_Event_Registration" ON race_monitoring.rfid_tag_assignments USING btree ("EventId", "RegistrationId");


--
-- Name: IX_rfid_tag_assignments_Event_Tag; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_rfid_tag_assignments_Event_Tag" ON race_monitoring.rfid_tag_assignments USING btree ("EventId", "TagScheme", "TagId");


--
-- Name: IX_route_deviations_RegistrationId_DetectedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_route_deviations_RegistrationId_DetectedAtUtc" ON race_monitoring.route_deviations USING btree ("RegistrationId", "DetectedAtUtc");


--
-- Name: IX_route_deviations_Status_DetectedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_route_deviations_Status_DetectedAtUtc" ON race_monitoring.route_deviations USING btree ("Status", "DetectedAtUtc");


--
-- Name: IX_runner_locations_RegistrationId_RecordedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_runner_locations_RegistrationId_RecordedAtUtc" ON race_monitoring.runner_locations USING btree ("RegistrationId", "RecordedAtUtc");


--
-- Name: IX_runner_status_histories_RegistrationId_ChangedAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_runner_status_histories_RegistrationId_ChangedAtUtc" ON race_monitoring.runner_status_histories USING btree ("RegistrationId", "ChangedAtUtc");


--
-- Name: IX_staff_incidents_EventId_OccurredAtUtc; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_staff_incidents_EventId_OccurredAtUtc" ON race_monitoring.staff_incidents USING btree ("EventId", "OccurredAtUtc" DESC);


--
-- Name: IX_staff_incidents_broom_checkpoint; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_staff_incidents_broom_checkpoint" ON race_monitoring.staff_incidents USING btree ("EventId", "CheckpointId") WHERE (("Kind")::text = 'BroomCheckpoint'::text);


--
-- Name: IX_staff_incidents_broom_pending_dnf; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE INDEX "IX_staff_incidents_broom_pending_dnf" ON race_monitoring.staff_incidents USING btree ("OccurredAtUtc") WHERE ((("Kind")::text = 'BroomCheckpoint'::text) AND ("DnfAppliedAtUtc" IS NULL));


--
-- Name: IX_staff_incidents_open_exit; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_staff_incidents_open_exit" ON race_monitoring.staff_incidents USING btree ("EventId", "UserId") WHERE ((("Kind")::text = 'OutOfZone'::text) AND ("ReturnedAtUtc" IS NULL));


--
-- Name: IX_supply_items_Name_Unit; Type: INDEX; Schema: race_monitoring; Owner: -
--

CREATE UNIQUE INDEX "IX_supply_items_Name_Unit" ON race_monitoring.supply_items USING btree ("Name", "Unit");


--
-- Name: sos_locations FK_sos_locations_sos_alerts_SosAlertId; Type: FK CONSTRAINT; Schema: device; Owner: -
--

ALTER TABLE ONLY device.sos_locations
    ADD CONSTRAINT "FK_sos_locations_sos_alerts_SosAlertId" FOREIGN KEY ("SosAlertId") REFERENCES device.sos_alerts("Id") ON DELETE CASCADE;


--
-- Name: event_checkpoints FK_event_checkpoints_event_distances_DistanceId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_checkpoints
    ADD CONSTRAINT "FK_event_checkpoints_event_distances_DistanceId" FOREIGN KEY ("DistanceId") REFERENCES event.event_distances("Id") ON DELETE CASCADE;


--
-- Name: event_distances FK_event_distances_race_events_EventId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_distances
    ADD CONSTRAINT "FK_event_distances_race_events_EventId" FOREIGN KEY ("EventId") REFERENCES event.race_events("Id") ON DELETE CASCADE;


--
-- Name: event_documents FK_event_documents_race_events_EventId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_documents
    ADD CONSTRAINT "FK_event_documents_race_events_EventId" FOREIGN KEY ("EventId") REFERENCES event.race_events("Id") ON DELETE CASCADE;


--
-- Name: event_prize_awards FK_event_prize_awards_event_prizes_PrizeId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_prize_awards
    ADD CONSTRAINT "FK_event_prize_awards_event_prizes_PrizeId" FOREIGN KEY ("PrizeId") REFERENCES event.event_prizes("Id") ON DELETE RESTRICT;


--
-- Name: event_prize_awards FK_event_prize_awards_event_registrations_RegistrationId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_prize_awards
    ADD CONSTRAINT "FK_event_prize_awards_event_registrations_RegistrationId" FOREIGN KEY ("RegistrationId") REFERENCES event.event_registrations("Id") ON DELETE RESTRICT;


--
-- Name: event_prize_awards FK_event_prize_awards_race_events_EventId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_prize_awards
    ADD CONSTRAINT "FK_event_prize_awards_race_events_EventId" FOREIGN KEY ("EventId") REFERENCES event.race_events("Id") ON DELETE RESTRICT;


--
-- Name: event_prizes FK_event_prizes_event_distances_DistanceId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_prizes
    ADD CONSTRAINT "FK_event_prizes_event_distances_DistanceId" FOREIGN KEY ("DistanceId") REFERENCES event.event_distances("Id") ON DELETE CASCADE;


--
-- Name: event_prizes FK_event_prizes_race_events_EventId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_prizes
    ADD CONSTRAINT "FK_event_prizes_race_events_EventId" FOREIGN KEY ("EventId") REFERENCES event.race_events("Id") ON DELETE CASCADE;


--
-- Name: event_registration_race_status_changes FK_event_registration_race_status_changes_event_registrations_~; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_registration_race_status_changes
    ADD CONSTRAINT "FK_event_registration_race_status_changes_event_registrations_~" FOREIGN KEY ("RegistrationId") REFERENCES event.event_registrations("Id") ON DELETE RESTRICT;


--
-- Name: event_registration_timeline FK_event_registration_timeline_event_registrations_Registratio~; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_registration_timeline
    ADD CONSTRAINT "FK_event_registration_timeline_event_registrations_Registratio~" FOREIGN KEY ("RegistrationId") REFERENCES event.event_registrations("Id") ON DELETE CASCADE;


--
-- Name: event_registrations FK_event_registrations_registration_groups_GroupId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_registrations
    ADD CONSTRAINT "FK_event_registrations_registration_groups_GroupId" FOREIGN KEY ("GroupId") REFERENCES event.registration_groups("Id") ON DELETE RESTRICT;


--
-- Name: event_reports FK_event_reports_race_events_EventId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_reports
    ADD CONSTRAINT "FK_event_reports_race_events_EventId" FOREIGN KEY ("EventId") REFERENCES event.race_events("Id") ON DELETE RESTRICT;


--
-- Name: event_staff_members FK_event_staff_members_organizer_staff_OrganizerStaffId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_staff_members
    ADD CONSTRAINT "FK_event_staff_members_organizer_staff_OrganizerStaffId" FOREIGN KEY ("OrganizerStaffId") REFERENCES event.organizer_staff("Id") ON DELETE RESTRICT;


--
-- Name: event_suspension_appeals FK_event_suspension_appeals_event_suspensions_SuspensionId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_suspension_appeals
    ADD CONSTRAINT "FK_event_suspension_appeals_event_suspensions_SuspensionId" FOREIGN KEY ("SuspensionId") REFERENCES event.event_suspensions("Id") ON DELETE CASCADE;


--
-- Name: event_suspensions FK_event_suspensions_race_events_EventId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.event_suspensions
    ADD CONSTRAINT "FK_event_suspensions_race_events_EventId" FOREIGN KEY ("EventId") REFERENCES event.race_events("Id") ON DELETE RESTRICT;


--
-- Name: prize_evidence_content FK_prize_evidence_content_prize_evidence_Id; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.prize_evidence_content
    ADD CONSTRAINT "FK_prize_evidence_content_prize_evidence_Id" FOREIGN KEY ("Id") REFERENCES event.prize_evidence("Id") ON DELETE CASCADE;


--
-- Name: prize_evidence FK_prize_evidence_event_prize_awards_AwardId; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.prize_evidence
    ADD CONSTRAINT "FK_prize_evidence_event_prize_awards_AwardId" FOREIGN KEY ("AwardId") REFERENCES event.event_prize_awards("Id") ON DELETE CASCADE;


--
-- Name: simulation_run_checkpoint_history FK_sim_run_cp_hist_result; Type: FK CONSTRAINT; Schema: event; Owner: -
--

ALTER TABLE ONLY event.simulation_run_checkpoint_history
    ADD CONSTRAINT "FK_sim_run_cp_hist_result" FOREIGN KEY ("SimulationRunResultId") REFERENCES event.simulation_run_results("Id") ON DELETE RESTRICT;


--
-- Name: identity_photos FK_identity_photos_users_user_id; Type: FK CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.identity_photos
    ADD CONSTRAINT "FK_identity_photos_users_user_id" FOREIGN KEY (user_id) REFERENCES iam.users(user_id) ON DELETE CASCADE;


--
-- Name: profiles FK_profiles_users_user_id; Type: FK CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.profiles
    ADD CONSTRAINT "FK_profiles_users_user_id" FOREIGN KEY (user_id) REFERENCES iam.users(user_id) ON DELETE CASCADE;


--
-- Name: user_device_tokens FK_user_device_tokens_users_user_id; Type: FK CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.user_device_tokens
    ADD CONSTRAINT "FK_user_device_tokens_users_user_id" FOREIGN KEY (user_id) REFERENCES iam.users(user_id) ON DELETE CASCADE;


--
-- Name: users FK_users_roles_role_id; Type: FK CONSTRAINT; Schema: iam; Owner: -
--

ALTER TABLE ONLY iam.users
    ADD CONSTRAINT "FK_users_roles_role_id" FOREIGN KEY (role_id) REFERENCES iam.roles(role_id) ON DELETE RESTRICT;


--
-- Name: payment_transactions FK_payment_transactions_payments_PaymentId; Type: FK CONSTRAINT; Schema: payment; Owner: -
--

ALTER TABLE ONLY payment.payment_transactions
    ADD CONSTRAINT "FK_payment_transactions_payments_PaymentId" FOREIGN KEY ("PaymentId") REFERENCES payment.payments("Id") ON DELETE CASCADE;


--
-- Name: photo_tags FK_photo_tags_photos_PhotoId; Type: FK CONSTRAINT; Schema: photo; Owner: -
--

ALTER TABLE ONLY photo.photo_tags
    ADD CONSTRAINT "FK_photo_tags_photos_PhotoId" FOREIGN KEY ("PhotoId") REFERENCES photo.photos("Id") ON DELETE CASCADE;


--
-- Name: aid_station_inventories FK_aid_station_inventories_aid_stations_AidStationId; Type: FK CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.aid_station_inventories
    ADD CONSTRAINT "FK_aid_station_inventories_aid_stations_AidStationId" FOREIGN KEY ("AidStationId") REFERENCES race_monitoring.aid_stations("Id") ON DELETE RESTRICT;


--
-- Name: aid_station_inventories FK_aid_station_inventories_supply_items_SupplyItemId; Type: FK CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.aid_station_inventories
    ADD CONSTRAINT "FK_aid_station_inventories_supply_items_SupplyItemId" FOREIGN KEY ("SupplyItemId") REFERENCES race_monitoring.supply_items("Id") ON DELETE RESTRICT;


--
-- Name: aid_station_supply_transactions FK_aid_supply_tx_inventories_InventoryId; Type: FK CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.aid_station_supply_transactions
    ADD CONSTRAINT "FK_aid_supply_tx_inventories_InventoryId" FOREIGN KEY ("AidStationInventoryId") REFERENCES race_monitoring.aid_station_inventories("Id") ON DELETE RESTRICT;


--
-- Name: broom_wagon_checkpoint_logs FK_broom_wagon_checkpoint_logs_broom_wagons_BroomWagonId; Type: FK CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.broom_wagon_checkpoint_logs
    ADD CONSTRAINT "FK_broom_wagon_checkpoint_logs_broom_wagons_BroomWagonId" FOREIGN KEY ("BroomWagonId") REFERENCES race_monitoring.broom_wagons("Id") ON DELETE RESTRICT;


--
-- Name: contingency_incidents FK_contingency_incidents_contingency_plans_ContingencyPlanId; Type: FK CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.contingency_incidents
    ADD CONSTRAINT "FK_contingency_incidents_contingency_plans_ContingencyPlanId" FOREIGN KEY ("ContingencyPlanId") REFERENCES race_monitoring.contingency_plans("Id") ON DELETE RESTRICT;


--
-- Name: emergency_assignments FK_emg_assignments_resources_ResourceId; Type: FK CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.emergency_assignments
    ADD CONSTRAINT "FK_emg_assignments_resources_ResourceId" FOREIGN KEY ("EmergencyResourceId") REFERENCES race_monitoring.emergency_resources("Id") ON DELETE RESTRICT;


--
-- Name: emergency_assignments FK_emg_assignments_responses_ResponseId; Type: FK CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.emergency_assignments
    ADD CONSTRAINT "FK_emg_assignments_responses_ResponseId" FOREIGN KEY ("EmergencyResponseId") REFERENCES race_monitoring.emergency_responses("Id") ON DELETE RESTRICT;


--
-- Name: emergency_decisions FK_emg_decisions_incidents_IncidentId; Type: FK CONSTRAINT; Schema: race_monitoring; Owner: -
--

ALTER TABLE ONLY race_monitoring.emergency_decisions
    ADD CONSTRAINT "FK_emg_decisions_incidents_IncidentId" FOREIGN KEY ("ContingencyIncidentId") REFERENCES race_monitoring.contingency_incidents("Id") ON DELETE RESTRICT;


--
-- PostgreSQL database dump complete
--



-- Lịch sử migration (mọi migration đã chạy)
INSERT INTO audit."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261112065505_InitialAudit', '10.0.12');
INSERT INTO device."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261017162239_InitialWearSos', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261005083653_InitialEvent', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261005111445_AddEventBannerImage', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261005130000_WidenRegistrationStringLimits', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261012123403_AddEventPackages', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261012130142_AddPromoCodes', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261012132538_AddAdminPackageOptions', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261012143354_AddRegistrationWindowAndDistanceTimes', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261012150619_AddEventEndDate', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261012162445_AddRegistrationQuotedPrice', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261012181210_AddEventStaffMembers', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261013120000_AddRegistrationCheckIn', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261015120000_AddRegistrationFinishTiming', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261015125331_FixPendingModelChanges', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261015142702_AddStartedAtUtcToRegistration', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261016120000_AddEventBibConfig', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261020053822_RemoveDistanceStartFinishLocations', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261020055913_RemoveDistanceElevationFields', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261021153000_AddDistanceBibConfig', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261025152230_AddEventSupplies', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261025155530_FixWeatherModel', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261026165331_AddRunnerEventDisputes', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261027082423_AddComplaintTitleAndEvidence', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261103041651_AddRegistrationRaceStatus', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261110143000_AddDistanceResultsPublished', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261111030201_AddSimulationDecisionSource', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261111033000_AddRegistrationSlotHeldUntil', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261111050000_AddSimulationCheckpointExports', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261111123000_AddStaffStationsJson', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261116010000_AddSimulationJournal', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261128084454_AddKitPickup', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261128194802_AddSuspensionAppealsReportsAndStaffTiming', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261130195322_AddRunnerTimelineKitAndChipStart', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261204190000_AddEventPrizes', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261207000000_AddComplaintCategoryDropEventDisputes', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261208190000_AddPackageOptionEffectiveWindow', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261212012034_AddNotificationDispatches', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261212020306_AddUserNotifications', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261212123407_AddRegistrationGroups', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261213080926_AddEventApparel', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261213212224_AddRegistrationBibName', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261214155315_AddEventCancellation', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261215090000_AddOrganizerStaff', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261217180507_AddPrizeEvidence', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261218083135_AddGroupTicketClaims', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261218120702_AddStaffDistance', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261221090052_AddPrizeEvidenceFileUrl', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261222113224_AddKitReceiptPhotos', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261222120000_AddPrizeEvidenceObjectKey', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261222163530_UnifyRunnerCheckIn', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261222174745_AddTicketActivation', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261223030607_AddSimulationRunHistory', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261228165552_AddRegistrationMedication', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261229163000_FixGroupTicketPrizeOwner', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261229164523_AddKitSupportResolution', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261229200000_StoreResultHundredths', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261230082748_AddRaceInProgressAndDistanceFinish', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261230200512_AddDistanceSchedule', '10.0.12');
INSERT INTO event."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261230214500_AddCheckpointsFromSavedCourses', '10.0.12');
INSERT INTO finance."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261011114027_InitialFinance', '10.0.12');
INSERT INTO finance."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261110133512_AddRefundSystemErrorClaim', '10.0.12');
INSERT INTO finance."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261208081220_AddManualRefundTransfers', '10.0.12');
INSERT INTO finance."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261208110725_AddVerifiedPayoutBankAccounts', '10.0.12');
INSERT INTO finance."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261208145358_AddRefundBankBin', '10.0.12');
INSERT INTO iam."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20260921164029_InitialIam', '10.0.12');
INSERT INTO iam."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20260921182559_AddOutboxAndEmailOtps', '10.0.12');
INSERT INTO iam."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261005120000_AddUsername', '10.0.12');
INSERT INTO iam."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261013180000_AddProfileAvatarUrl', '10.0.12');
INSERT INTO iam."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261013190000_AddUserMustChangePassword', '10.0.12');
INSERT INTO iam."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261020103000_AddUserIdNumber', '10.0.12');
INSERT INTO iam."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261212012026_AddUserDeviceTokens', '10.0.12');
INSERT INTO iam."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261218083622_ProtectTicketClaimAccounts', '10.0.12');
INSERT INTO iam."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261231021600_AddIdentityPhotos', '10.0.12');
INSERT INTO map."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261011110212_InitialMap', '10.0.12');
INSERT INTO payment."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261005104409_InitialPayment', '10.0.12');
INSERT INTO payment."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261012123354_AddPackagePurpose', '10.0.12');
INSERT INTO payment."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261012130202_AddPaymentDiscountSnapshot', '10.0.12');
INSERT INTO payment."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261111033100_UniquePaymentTransactionCode', '10.0.12');
INSERT INTO payment."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261212123420_AddGroupPaymentParent', '10.0.12');
INSERT INTO payment."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261213032256_GroupPaymentPendingUnique', '10.0.12');
INSERT INTO photo."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261021150530_InitialPhoto', '10.0.12');
INSERT INTO photo."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261026115659_AddPhotoIsPublished', '10.0.12');
INSERT INTO photo."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261128195344_AddPhotoDisputeKind', '10.0.12');
INSERT INTO photo."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261222072921_AddPhotoOcrConfigAndTiming', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261014013255_InitialRaceMonitoring', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261026052256_AddCoordinatorEntities', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261026094939_DropRaceMonitoringSosAlerts', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261027044213_AddEmergencyResponseCancellationAndAssignmentUniqueness', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261027145538_AddRaceEventLogs', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261123102433_AddCutoffWarnings', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261124050820_AddRfidTagAssignments', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261128040255_AddStaffIncidents', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261128194338_AddBroomCheckpointArrivals', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261130153322_AddRfidReaders', '10.0.12');
INSERT INTO race_monitoring."__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ('20261130195345_AddOpsNotifications', '10.0.12');

COMMIT;
