@AGENTS.md

# RaceDay WebAPI — Claude Code notes

`AGENTS.md` (imported above) and `.cursor/rules/` hold the architecture rules. This file records feature notes that are not obvious from the code.

## Running

```bash
dotnet build RaceDay.slnx
dotnet test RaceDay.slnx
dotnet test tests/RaceDay.Modules.RaceMonitoring.UnitTests
```

Local Docker stack: `deploy/docker-compose.yml` (service `api` → container `deploy-api-1`, `http://localhost:5080`, Swagger at `/swagger`); `deploy/dev-up.ps1` starts it. The frontends (admin-fe on 3001, UserWeb on 3000) call this API. After backend changes, rebuild the `api` image (`docker compose -f deploy/docker-compose.yml up -d --build api`) or the frontends keep hitting the old code. EF migrations apply at startup.

## Real-time: SSE vs SignalR

- **SSE** (`Results.ServerSentEvents`, `System.Net.ServerSentEvents`) is used for one-way server → browser feeds: Positioning live positions/alerts (`PositioningModule.cs`), race event log timeline (`RaceEventLogSse`), and cut-off warnings (`CutoffWarningSse`). Browsers open them through the frontend's same-origin proxy, which adds the JWT from the session cookie (`EventSource` cannot send headers).
- **SignalR** (WebSocket) is only used by the Simulation module (`SimulationHub`).
- SSE items are serialized with the default HTTP JSON options (camelCase). The SSE `event:` name is what the browser subscribes to, so renaming a kind is a breaking change for admin-fe.
- Send a heartbeat (15 s) so proxies don't drop idle streams, and set `Cache-Control: no-store` + `X-Accel-Buffering: no`.

## Cut-off monitoring & Emergency (added 2026-11-23)

Warns Admin and Race-staff when a started runner has not passed a checkpoint before its cut-off. Module: `src/Modules/RaceMonitoring`. UI: admin-fe Emergency page ("Khẩn cấp").

**Flow**

1. `CutoffWarningMonitor` (BackgroundService, Infrastructure) sends `DetectCutoffWarningsCommand` every `IntervalSeconds`. The first tick waits one interval because the seeder migrates the schema at startup.
2. `DetectCutoffWarningsCommandHandler` reads race-day events (today and yesterday in the race time zone) via `IEventCutoffScheduleQuery` (Event.Contracts, implemented in `Event.Infrastructure/Events/EventCutoffScheduleQuery.cs`) and first passages from checkpoint scans.
   - Raises one warning per (registration, checkpoint) when cut-off + grace period is over, the runner has started (scan, start time or status Running, when `RequireStartEvidence`), and there is no passage at that checkpoint or any later one.
   - Skips runners with race status Finished, DNS, DNF, DQ.
   - Auto-resolves active warnings: `PassedCheckpoint`, `PassedLaterCheckpoint`, or `RunnerStatusChanged`.
   - One failing event is logged and does not stop the others.
3. `CutoffWarningPassageResolver` is also called from `CheckpointScanRecorder` so a late scan closes the warning immediately instead of on the next tick.
4. Changes are saved, then published to `InMemoryCutoffWarningBroker` (singleton, registered as both `ICutoffWarningBroker` and `ICutoffWarningPublisher`), and pushed to open SSE streams.

**Cut-off times**: checkpoint cut-off is the organizer's local "HH:mm" (also `H'h'mm`, or a full ISO timestamp). `CutoffClock.ToUtc` converts it with the event date and `TimeZoneId`; a time earlier than the distance start is treated as next day (overnight ultras).

**Data**: table `race_monitoring.cutoff_warnings` (entity `Domain/Entities/RunnerMonitoring/CutoffWarning.cs`, migration `20261123102433_AddCutoffWarnings`). Unique index on (RegistrationId, CheckpointId). Names, BIB and last passage are snapshots; no cross-schema foreign keys. Rows are never deleted: status is `Active` → `Resolved` (system) or `Dismissed` (staff, with optional note ≤ 500 chars).

**Endpoints** (`RaceMonitoringModule.cs`, group `/api/v1/race-monitoring`, policy `OrganizerOrRaceStaff`):

| Method | Path | Notes |
| --- | --- | --- |
| GET | `/cutoff-warnings` | `eventId?`, `status` = Active (default) / Resolved / Dismissed / All, `search` (BIB, name, checkpoint), `page`, `pageSize`; returns `events` with counts per event |
| GET | `/cutoff-warnings/stream` | SSE: `ready`, `heartbeat` (15 s), `CutoffWarningRaised`, `CutoffWarningResolved`, `CutoffWarningDismissed`; closes when the JWT expires |
| GET | `/cutoff-warnings/{id}/passages` | last passage + up to 50 scans, newest first |
| POST | `/cutoff-warnings/{id}/dismiss` | body `{ note? }`; only changes status, never touches registrations, scans or timeline |

**Access** (`CutoffWarningAccess`): Admin sees every event; others only events where they are organizer or Active Race-staff (same rule as the SOS dashboard, `IEventSosOpsAccessQuery`). The SSE stream re-checks access per event (cached 30 s) and fails closed.

**Config** (`appsettings.json` → `RaceMonitoring:CutoffMonitoring`): `Enabled` (true), `IntervalSeconds` (30, min 5), `GracePeriodSeconds` (120, lets late RFID uploads land first), `LookBackHours` (12), `RequireStartEvidence` (true), `TimeZoneId` (`Asia/Ho_Chi_Minh`).

**Limit**: the broker is in-memory, so live notifications only reach clients connected to the same API instance. Running more than one API instance needs a shared channel (e.g. Redis pub/sub). The list endpoint is always correct because it reads the database.

**Tests** (`tests/RaceDay.Modules.RaceMonitoring.UnitTests`): `Domain/CutoffWarningTests.cs`, `Application/CutoffClockTests.cs`, `Application/DetectCutoffWarningsHandlerTests.cs`, `Application/CutoffWarningPassageResolverTests.cs`, `Api/CutoffWarningSseTests.cs` (wire format: event names and camelCase fields admin-fe reads, per-event filtering). The test project references the RaceMonitoring Api project and `Microsoft.AspNetCore.App` for the SSE tests.

## Simulator → race timeline (added 2026-11-25)

Simulated checkpoint crossings appear on the Race-staff "Timeline trực tiếp" (admin-fe) as RFID rows marked simulated.

- `SimulationTimelineFeed` (Simulation.Application) is a second `ISimulationBroadcaster` behind `CompositeSimulationBroadcaster`: it diffs each snapshot's splits and queues only new crossings. `SimulationTimelineWorker` (Simulation.Api, BackgroundService) writes the queue to `ISimulationTimelineSink` (RaceMonitoring.Contracts), outside the clock tick.
- `SimulationTimelineSink` (RaceMonitoring.Application) writes `RaceEventLog` rows only — `SourceType = "Simulation"`, SourceId stable per (run, runner, course checkpoint), metadata `scanMethod: RFID` + `simulationRunId`. **No `checkpoint_scans` row**, so cut-off monitoring ignores simulated passes. OccurredAtUtc = official start (event date + distance/event start, `Simulation:StartTimeZone`, same anchor as the result commit) + interpolated sim time (microseconds).
- The first snapshot of a run on a distance (create, Reset, New Run, or after an API restart) deletes every other simulated run's rows for that distance and sends SSE `RaceEventLogsCleared { eventId, eventDistanceId, simulationRunId }`.
- Chip time: `RaceEventLogChipStarts` adds `chipStartAtUtc` (first pass at a Start-type checkpoint, simulated and real kept apart) to list/get/SSE; admin-fe shows `occurredAt − chipStart` as `HH:MM:SS.mmm`.
- Map course checkpoints → `event_checkpoints`: saving the map (`UpsertCourseCommandHandler`) calls `IEventCheckpointSync` (Event.Contracts). Match by ExternalId, then same type within 1 m; removing a checkpoint that has scans, timeline rows or passages (`ICheckpointActivityQuery` + Event passages) throws and the course is not saved.
- Tests: `CheckpointCourseSyncTests` (Event), `SimulationTimelineSinkTests` (RaceMonitoring), `SimulationTimelineFeedTests` (Simulation).

## Race times are Vietnam wall-clock (since 2026-11-27)

`EventDate`, `StartTime`, `EndDate` and distance `StartAt`/`EndAt` hold what the organizer types in UserWeb (no offset, never converted by the frontends), which is Vietnam time. Compare them with UTC instants only through `RaceDay.Shared.Application.Time.RaceLocalTime` (`ToUtc(date, time)`, `Today(utcNow)`, `TryFindZone`; falls back to a fixed UTC+07 zone when the host has no tz data).

- Uses it: finish result time (`FinishCommands`), DNS gate (`ChangeRaceStatusCommand`), refunds/payout phase (`LedgerCalculator`), dispute "last month" window, event-date validation, positioning race-day window (`EventOrganizerAccessQuery.StartsAtUtc`), simulation official start (`Simulation:StartTimeZone` = `Asia/Ho_Chi_Minh` in docker-compose and appsettings.Development). Cut-off monitoring uses `CutoffClock` with the same zone.
- Before this, the first four read the clock as UTC (7 h late: a 06:00 race could not record a finish before 13:00 and refunds counted UTC dates). Results already stored are not recomputed.
- `deploy/sql/seed_system_test_event.sql` stores the Vietnam clock of `-StartAt`.
- **Not changed (watch is out of scope):** `RunnerRaceDayQuery.GetPrimaryAsync`, used only by `POST /api/v1/device/sos` (wear token), still takes "today" as the UTC date and picks the runner's registration whose `EventDate` is closest. Between 00:00 and 07:00 Vietnam time a runner with races on consecutive days can have an SOS attached to the wrong race (ties are unordered). Fix it before bringing the watch back: use `RaceLocalTime.Today`, prefer the race whose race-day window contains now, and add a tie-breaker.

## Staff QR check-in & out-of-zone alerts (added 2026-11-27)

Staff and Photographers share GPS (Positioning module) only after checking in with the organizer's rotating QR.

- `StaffCheckInCodes` (Application) is stateless: QR text = `raceday-staff-checkin:{eventId:N}:{window}:{hmac}` with 60 s windows (unix seconds / 60), plus 5 s grace after rotation. Key: `Positioning:CheckInSecret`, else derived from `Jwt:SigningKey`, else random per process.
- Endpoints (group `/api/v1/positioning/events/{eventId}`): `GET /check-in-code` (organizer only → `{ payload, issuedAtUtc, expiresAtUtc, serverNowUtc }`), `POST /check-in` `{ code }` (active Staff/Photographer; wrong code → 400 with `StaffCheckInRules.WrongCode`), `DELETE /check-in`.
- Check-in state lives in Redis (`CachedStaffCheckInStore`, key `positioning:checkin:{event}:{user}`, 24 h). `POST /positions` from a staff member who has not checked in returns 403 `{ error, zoneStatus: "not-checked-in" }`; organizers are exempt.
- Window: check-in opens 3 days before the earliest start (`StaffCheckInRules.OpensDaysBefore`) or inside a runner check-in window, with no closing time; out-of-zone alerts open 1 h before the start (`PositioningAccess.RaceDayOpensAt`). Both closed for Cancelled/Completed/Suspended.
- Out-of-zone alerts (`PositionAlert.UserId`) are delivered by `PositionEventStream` only to the listener whose user left the zone, on both `/alerts` and `/positions/live`. Organizers and other staff no longer get them; the live map still shows positions.
- UI: UserWeb organizer "Quản lý nhân sự" → "QR check-in nhân sự" (`StaffCheckInQrDialog`); StaffMobile drawer Check-in toggle → `StaffCheckInScanScreen`.
- Test data: `deploy/sql/seed_staff_checkin_outzone.sql` (re-run to move the start to now + 30 min).

## Staff incidents: out-of-zone log & staff reports (added 2026-11-27, feed 2026-11-28)

Organizer page "Thông báo" (UserWeb `organizer/events/[id]/notifications`; the old `/staff-incidents` URL redirects) is a read-only notification feed: who did what, when — left the zone, came back, sent a report from StaffMobile (drawer → "Báo cáo"). View only; organizers follow up over their own chat apps. There is no handling workflow and none is planned.

- Table `race_monitoring.staff_incidents` (entity `Domain/Entities/StaffMonitoring/StaffIncident.cs`), `Kind` = `OutOfZone` | `Report`. Name, role and zone labels are snapshots; no cross-schema foreign keys. Report types reuse `ContingencyIncidentType`; `StaffIncidentTypes.All` (Contracts) must match it (unit test).
- Positioning → RaceMonitoring through `IStaffIncidentSink` / `IStaffIncidentQuery` (RaceMonitoring.Contracts, implemented by `StaffIncidentStore` in Infrastructure).
- Out-of-zone rows are written only on zone changes, never per GPS sample: `CachedPositionTracker` reports `BecameOutside` / `BecameInside` (inside while the last known state was outside or unknown, e.g. after the 2-minute Redis entry expired). Exit → insert; return → `ExecuteUpdate` sets `ReturnedAtUtc`. Unique filtered index `IX_staff_incidents_open_exit` (EventId, UserId where open) makes a repeated exit a no-op. Only inside the alert window (1 h before start). A failed write is logged and never fails `POST /positions`.
- Endpoints (group `/api/v1/positioning/events/{eventId}`): `POST /reports` multipart (`incidentType`, `description` ≤ 1000, `latitude`/`longitude`/`accuracyMeters` optional, `photo` ≤ 5 MB JPG/PNG/WEBP/HEIC → `IFileStorage` folder `staff-reports`); active Staff/Photographer only, from 1 h before start, no QR check-in needed. `GET /staff-incidents?group=&search=&page=&pageSize=` for the event organizer or Admin returns the feed (`StaffIncidentStore.ListActivityAsync`, one UNION ALL query): newest first, `type` = `LeftZone` | `ReturnedToZone` | `Report`, so one out-of-zone row gives two notifications (the return entry has no location; return GPS is not stored). `group` = `Zone` | `Report` | empty. Also `zoneCount`, `reportCount`, `currentlyOutsideCount`, `serverNowUtc`.
- UserWeb polls the feed every 30 s while the tab is visible (no SSE) and marks entries newer than the organizer's last visit as "Mới" (per browser, localStorage).
- Limit: if a staff member stops sharing GPS while outside, the row stays open ("Đang ở ngoài") until their next inside sample.
- Tests: `PositioningTests` (exit/return logging, report validation and window, list access), `RaceMonitoring.UnitTests/Domain/StaffIncidentTests.cs`. `StaffIncidentStore` (Postgres-specific filtered index, ILike, UNION ALL feed) has no automated test in the repo; the feed was checked by hand against PostgreSQL 16 on 2026-11-28.

## Ranking, chip time, CCCD check-in (added 2026-11-28)

- **Ranking** (`Event.Application/Registrations/LeaderboardRanking.cs`) is the only place that orders results: public leaderboard + PDF, `leaderboards/mine`, rank returned by manual result edits. Categories = distance + gender only (Male/Female; stored `Nam`/`Nữ`/`M`/`F` match too). `ResultSeconds` is `numeric(12,2)` (hundredths, `ResultTime`), shown as `HH:mm:ss.ff`. Equal `ResultSeconds` share the rank (1, 2, 2, 4); inside a tie: earlier finish crossing, then BIB, then Id. `GET /event/leaderboards/mine` accepts optional `eventId`, `distanceId`, `gender`; with gender the rank is the gender rank. It returns only distances whose results the organizer has published (`EventDistance.ResultsPublished`), like the public leaderboard.
- **Chip time everywhere**: `ResultSeconds` = finish − the runner's own start. A scan at a `Start`-type checkpoint (RFID or staff) calls `IRegistrationChipStartRecorder` (Event.Contracts) from `CheckpointScanRecorder`, which keeps the earliest crossing in `StartedAtUtc` (`EventRegistration.RecordChipStart`; ignored once a result exists or for DNS/DNF/DQ). `/finish` falls back to the official start only when no start crossing exists. Simulation runners all start at sim time 0, so chip = gun there.
- **CCCD check-in**: `POST /event/check-in` body `{ eventId, bib? | idNumber? | qrPayload? }` (priority in that order). `idNumber` ignores spaces, dots and dashes; two Confirmed registrations with the same number → 400 (use BIB/QR). admin-fe scanner and StaffMobile have a BIB/CCCD toggle; CCCD needs network (nothing stores CCCD offline).
- **Broom wagon** = Race-staff with duty station `duty:broom` ("Xe chốt đoàn", picked in UserWeb Quản lý nhân sự). No zone, so never out-of-zone; admin-fe Race-staff map shows them with an amber "XC" marker. Checkpoint arrival + automatic DNF: see "Broom wagon sweep" below. The old `BroomWagon` / `BroomWagonCheckpointLog` / `ContingencyPlan` entities are still unused.

## Roles (since 2026-11-29)

- **Admin** = monitor only: user accounts (Iam), audit log, platform dashboard. No event actions.
- **Manager** approves/rejects events, runs package catalog, suspends events, decides suspension appeals and handles runner reports (all under `/api/v1/event/manager`, policy `ManagerOnly`).
- **Organizer** role is assigned automatically when the package is paid (`PackagePaymentCompletedEventHandler` → draft event → `RaceEventCreated` → `OrganizerRoleRequired` → IAM). Nobody approves organizers.

## Suspension & appeal (added 2026-11-29)

- `POST /event/manager/{eventId}/suspend` `{ reason }`: Approved / RegistrationOpen / Closed → Suspended (hidden from public lists, no new registrations; registrations, payments, results untouched) and stores a row in `event.event_suspensions` with the previous status. Audit `RaceEventSuspended`.
- `GET /event/manager/events?status=&search=&page=` (every non-draft event): `canSuspend`, `suspendedByManager`, `appealCount`, `hasPendingAppeal`. admin-fe Manager → "Giải chạy" shows "Chi tiết" when an appeal exists.
- Organizer: `GET /event/organizer/{eventId}/suspension` → `kind` = `manager` | `package-expired` | null, reason, `canAppeal`, appeal history; `POST /event/organizer/{eventId}/suspension/appeals` `{ message ≤ 2000, evidenceLinks? ≤ 5 }`. One pending appeal per suspension (filtered unique index `IX_event_suspension_appeals_pending`); after a decline the organizer may appeal again. UserWeb: banner in `OrganizerShell` on suspended events → `organizer/events/[id]/appeal`.
- Manager: `GET /event/manager/{eventId}/suspension` (current + history), `POST /event/manager/suspension-appeals/{appealId}/approve` `{ note? }` (lifts: restores the previous status; refused if the package has expired) and `/decline` `{ note }`. **Approving an appeal is the only way to lift a suspension.** Audits `RaceEventSuspensionAppealed`, `RaceEventSuspensionLifted`, `RaceEventAppealDeclined`.
- Package-expiry locks (`PackageExpiryLockHostedService`) create no suspension row, so they cannot be appealed.

## Complaint categories (added 2026-12-07)

- `event_complaints."Category"` (enum `ComplaintCategory`, stored as string, default `Other`). API values (`ComplaintCategories`): `result-time`, `ranking`, `missing-checkpoint`, `disqualification`, `certificate`, `registration-info`, `checkin-kit`, `organization`, `other`. `POST /event/complaints` takes optional `category` (missing = other). Race-staff timing reports are `ResultTime`; prize-not-received complaints are `Organization`. No age-group category: the project has no age groups.
- Recipient follows the table: complaints go to the organizer; Manager-only issues (safety/fraud/misinformation) use `event_reports`; system-error payment issues use `refund_requests` (`IsSystemErrorClaim`). There is no `SendTo` column.
- `event_disputes` (`EventDispute`, `/event/disputes`) was dropped in migration `AddComplaintCategoryDropEventDisputes` (hand-written).

## Runner reports to Manager (added 2026-11-29)

- Table `event.event_reports`. Only a runner with a Confirmed/Finished registration of the event can send (`POST /event/{eventId}/reports` `{ category: safety|fraud|misinformation|organization|other, title ≤ 200, content ≤ 2000, evidenceLinks? ≤ 5 }`), at most 3 open reports per runner and event. `GET /event/{eventId}/reports/mine` → `canReport` + own reports (no reporter fields).
- Only Manager sees them: `GET /event/manager/reports?status=open|resolved|dismissed|all&eventId=&search=` and `POST /event/manager/reports/{id}/handle` `{ decision: resolved|dismissed, note }`. Organizers never see reports (unlike complaints). Audits `EventReportSubmitted`, `EventReportHandled`.

## Race-staff timing reports (added 2026-11-29)

- Reuse complaints: `POST /event/{eventId}/timing-reports` `{ distanceId, bibNumber?, title, content, evidenceLinks? (0–5) }`, active Race-staff of the event only. Stored in `event_complaints` with `Source = RaceStaff` (+ `BibNumber`); runner complaints keep `Source = Runner` and still need 1–5 links. Complaint DTOs carry `source` (`runner` | `race-staff`) and `bibNumber`; the organizer replies on the existing complaints page. Staff read their own through `GET /event/complaints/mine?eventId=`.

## Broom wagon sweep (added 2026-11-29)

- `ReportPositionCommandHandler` (Positioning): for a `duty:broom` sample with accuracy ≤ 50 m, inside the race-day window, every map course checkpoint (not `start`) within 50 m (`BroomArrivalRadiusMeters`, much tighter than the 500 m staff zone) goes to `IBroomWagonArrivalSink` (RaceMonitoring.Contracts). The receipt carries `broomCheckpoint` (label) when a new arrival was recorded.
- `BroomWagonArrivalSink` maps the course checkpoint to the event checkpoint (`EventCutoffCheckpoint.ExternalId`), ignores samples before the distance start (distance `StartAt`, else event `StartTime`) and stores one row per (event, checkpoint) in `race_monitoring.staff_incidents` with `Kind = BroomCheckpoint` (`ZoneName` = "21K · CP2 (km 10)", unique filtered index `IX_staff_incidents_broom_checkpoint`). The organizer "Thông báo" feed shows it as type `BroomArrived` (group `Broom`).
- The cut-off monitor tick also sends `ApplyBroomDnfCommand`: after the same grace period (120 s), runners of that distance with race status Running and no passage at that checkpoint or any later one become DNF through `IBroomDnfWriter` (Event.Contracts → `BroomDnfWriter`, writes `race_status_changes` with the broom staff as actor and reason "Xe chốt đoàn qua CP… lúc HH:mm…"). `DnfCount` + BIB list go back to the feed row. Runners not marked Running (no start read) are not touched.
- Limits: when two distances share a checkpoint location the broom triggers both; DNF cannot be undone (domain rule), so a late scan after the sweep does not bring the runner back.

## Audit additions (added 2026-11-29)

- `AuditRecordIntegrationEvent` (Shared.Application.Messaging) = generic audit row (action, actor or "system", resource, JSON payload), written by AuditLog as is.
- Event: `BibAssigned` (manual/auto/auto-approval), `BibConfigUpdated`, `ResultRecorded` (finish scan), `ResultCreated` / `ResultUpdated` / `ResultDeleted` (previous + new seconds), `ResultsPublished` / `ResultsUnpublished`.
- Photo: `PhotoTagCorrected` (previous BIBs), `PhotoDiscarded`, `PhotoDisputeApproved`, `PhotoDisputeRejected`, `PhotoRemovedOnRequest`.

## Photo removal requests (added 2026-11-29)

- `photo.photo_disputes.Kind` = `WrongTag` (default, existing flow) | `Removal`. Runner: `POST /photo/photos/{id}/disputes` `{ reason, kind: "removal" }`; the photo goes to RunnerReported (hidden) like any dispute. The event's photographer approves → `PhotoAsset.RemoveAtRunnerRequest()` (Discarded, unpublished, tags cleared, file kept in storage) or rejects → photo restored. DTOs carry `kind` (`wrong-tag` | `removal`).

## Kit pickup (added 2026-11-28)

- Check-in records presence; kit handover is a separate confirmation after a committed check-in. Window per event: `RaceEvent.KitPickupOpensAt/ClosesAt` (Vietnam wall-clock, `timestamp without time zone`) + `KitPickupLocation`; both null = default `KitPickupPolicy`: earliest start (distance `StartAt`, else event `StartTime`) − 3 h → start. No start time = nothing enforced.
- Per distance (2026-12-31): a runner follows `EventDistance.CheckInOpensAt/ClosesAt`, else the event window, else that distance's own start − 3 h → start. `EventDistance.StartDate/EndDate` null = `RaceEvent.EventDate`; read them through `DistanceSchedule`. After «Xuất phát = bây giờ» (`StartedAtUtc`) the distance takes no check-in or kit handover, even inside the window (`DISTANCE_STARTED`). Migration `20261230200512_AddDistanceSchedule`.
- New check-ins and kit handovers outside the window return 400 `{ error, code: "KIT_OUTSIDE_WINDOW" }` for every role, including organizer/Admin. Legacy `outsideWindowReason` inputs do not bypass the window. Read-only preview and replay of an already committed action remain available.
- Proxy pickup: `proxyName` + `proxyIdNumber` (both or neither) stored on the registration; responses and audit carry only the last 4 digits. Result also returns shirt type/size/colour so staff hand over the right shirt.
- Offline replays send `capturedAtUtc` (accepted within 24 h) so check-in is judged at scan time even if synchronization happens after closing. Outside-window captures are rejected without automatic retry with a reason; expired/future captures return `CHECK_IN_CAPTURE_INVALID` instead of falling back to now. Kit handover uses server time and requires an already synchronized check-in. CCCD lookup needs network.
- Audit `KitCollected` (staff, time, proxy name + last 4, outside flag, reason). Endpoints: `GET /event/{id}/kit-pickup` (organizer, Admin, active staff), `PUT /event/organizer/{id}/kit-pickup` `{ opensAt, closesAt, location, distances: [{ distanceId, opensAt, closesAt }] }` (yyyy-MM-ddTHH:mm Vietnam time). UserWeb: card "Nhận race kit" on Cấu hình BIB. Migration `20261128084454_AddKitPickup`.

## Identity photo, complete profile, registering for others (added 2026-12-31)

- **Photo lives in the profile**, one per account (`iam.identity_photos`): `POST /iam/me/identity-photo` (form `file` ≤ 5 MB JPG/PNG, `documentType` = `cccd` | `passport`, `isGuardianDocument`, `consent`), `GET /iam/me/identity-photo`, `DELETE /iam/admin/users/{id}/identity-photo` (consent withdrawn). The API re-encodes the image, encrypts it (`IdentityPhotoStore`, AES-256-GCM) and writes it to `IPrivateByteStorage`; no URL is ever returned and nothing deletes photos on a schedule. Settings: `Storage__R2__PrivateBucket`, `Iam__IdentityPhoto__EncryptionKey` (see README).
- **QR only, no OCR** (`IdentityCardQrReader`, ZXingCpp + SkiaSharp). A readable CCCD QR returns `fields` for the form; otherwise `qrDetected = false`, the photo is still saved and clients show no message. The profile changes only on `PUT /iam/me`. CMND is not accepted: 12-digit CCCD or passport (`InputRules`, `IdentityDocuments`).
- **Complete profile required** (`ProfileCompletenessGuard`, code `PROFILE_INCOMPLETE`) for a single registration, a group, `lookup-member` and `activate-ticket`. Seed accounts have no photo: `Iam__RequireCompleteProfile=false`.
- **Group form starts with the email**: `POST /event/{id}/registration-groups/lookup-member`. A member with an account gets masked values (`PrivacyMask`, `09xxxx94xx`) and locked fields; the client sends those fields empty and the server fills them from the profile (`GroupMemberAccounts`).
- **Ticket goes straight to the member's account** when the recipient email belongs to an active, verified account (`TicketAutoClaim`: at payment, after an email correction, and for waiting tickets when the member opens `registrations/mine`). The claim link is only for people without an account.
- **Check-in desk**: a scan only opens the runner panel (`check-in/preview`, now with date of birth, gender, photo flags and `identityMismatches`); `POST /event/check-in` is sent on «Xác nhận check-in». `GET /event/registrations/{id}/identity-photo` works only inside the distance's check-in window, for checked-in race staff, the organizer or Admin, and is audited (`IdentityPhotoViewed`).

## Prizes and prize payouts (added 2026-12-05, branch `feature/event-prizes`)

Replaces the free-text `race_events."RewardsJson"` (column dropped, no data carried over; `rewards` is gone from `RaceEventDto` and `PUT /organizer/{id}/profile`).

- **Prizes** = table `event.event_prizes` (`Domain/Prizes/EventPrize.cs`): one row per (distance, gender, rank), unique index `IX_event_prizes_DistanceId_Gender_Rank`; FK to `race_events` and `event_distances` (both cascade). Gender is `Male` / `Female` only (no overall or age groups). `Title` defaults to "Top N" in the UI, never empty; `Amount` = whole VND (0 = goods only, then `Reward` is required); `Reward` = other prizes as text.
- `PUT /api/v1/event/organizer/{eventId}/prizes` `{ prizes: [{ distanceId, gender: male|female, rank, title, amount, reward? }] }` replaces all prizes (transaction, `EventPrizeRepository.ReplaceForEventAsync`). Organizer or Admin, only while the event is Draft/Rejected (`RaceEvent.AssertCanReplacePrizes`). Read through `GET /event/{id}` → `prizes` (other endpoints that return `RaceEventDto` leave `prizes` null = not loaded).
- **Awards** = table `event.event_prize_awards` (`EventPrizeAward`), created by `SetDistanceResultsPublishedCommandHandler` when a distance is published and has no awards yet (`PrizeAwarding.Compute`: `LeaderboardRanking` per gender, ties share the rank and each gets the full prize, so 1, 2, 2 → no Top 3). One award per registration (unique `RegistrationId`). Title/amount/reward are snapshots.
- Status: `Notified` (A, money > 0) → `Paid` (B, organizer confirmed) → `Received` (runner confirmed, final). From `Paid` the runner can report `NotReceived` (C); the organizer confirms again → `Paid`. Prizes with amount 0 start as `Received` (goods handed out at the closing ceremony). Runners of a published distance without an award get `prize.status = not_eligible` in the API (no row stored).
- Runner endpoints (owner only): `PUT /event/registrations/{id}/prize/bank-account` `{ bankName, accountNumber, accountHolder }` (while Notified/NotReceived), `POST .../prize/received`, `POST .../prize/not-received` `{ note?, evidenceLinks? }` → creates an `EventReport` for Manager and an `EventComplaint` for the organizer, title "Người chạy chưa nhận thưởng" (no 3-open-reports limit). `RegistrationDto.prize` is filled only by `registrations/mine` and `registrations/{id}` for the owner.
- Organizer endpoints: `GET /event/organizer/{eventId}/prize-awards` (awards + bank account + per-distance publish state), `POST /event/organizer/{eventId}/prize-awards/{awardId}/confirm-paid` (needs a bank account).
- **Locks**: unpublishing a distance is refused once any award of it has `PaidAtUtc` (money sent); otherwise unpublish deletes its awards and the next publish recomputes. While a distance is published, manual result create/update/delete (`LeaderboardCommands`), DNS/DNF/DQ changes (`ChangeRaceStatusCommand`) and new finish scans (`FinishCommands`) are refused (`EventDistance.EnsureResultsEditable`). RFID chip finishes (`RegistrationChipFinishRecorder`) and simulation commits are not blocked.
- Audit: `PrizesUpdated`, `PrizeAwardsCreated`, `PrizeAwardsCleared`, `PrizeBankAccountSubmitted`, `PrizePaidConfirmed` (last 4 digits only), `PrizeReceivedConfirmed`, `PrizeNotReceivedReported`. admin-fe "Nhật ký" has no Vietnamese labels for them yet.
- Migration `20261204190000_AddEventPrizes` was written by hand (no `dotnet ef` on the machine that wrote it) together with the snapshot; run `dotnet build`, `dotnet ef migrations has-pending-model-changes` and the tests before merging. Seed SQL files no longer insert `RewardsJson`. `clear_and_seed.sql` seeds Grand Marathon prizes (every distance, Nam/Nữ Top 1–3) and awards for the published 5KM (An, Bình, Dũng Nam Top 1–3; Hoa Nữ Top 1) and 3KM (Sơn Nam Top 1), all `Notified` without a bank account.
- Tests: `Domain/EventPrizeTests.cs`, `Application/PrizeAwardingTests.cs`.

## Known pre-existing issues (as of 2026-11-23)

- `Event.IntegrationTests`: 27 failures because Postgres-specific migrations run on SQLite. Not caused by the cut-off work.
- Build warning MSB3277 (EF Core Relational 10.0.4 vs 10.0.12) from the RaceMonitoring Api project.

## Open work & gaps (as of 2026-11-29)

Checked against the registration document (FA26SE081, section c "Functional Requirements" and d "Non-Functional") and the 2026-11-29 session. "Not found" means no code for it in this repo; frontend notes are in admin-fe / UserWeb `CLAUDE.md`.

### Missing compared with the registration document

| Requirement | State |
| --- | --- |
| Race-staff import CSV timing data; Organizer reviews manual/CSV imports | Not found. Results come only from finish scans, RFID, simulation and one-by-one `LeaderboardCommands` (create/update/delete). |
| Recover a lost QR after identity check (same BIB) | Not found. Check-in by BIB or CCCD lookup covers "runner has no QR" at the kit desk only. |
| Escalate BIB replacement to the Organizer, keep the registration, audit the change | Not found (no request/approve flow; `BibAssigned` audit only covers approval). |
| Photo-use consent at registration | Not found. Registration stores `LiabilityAccepted`; UserWeb also asks for payment terms. |
| Photographer retries failed OCR jobs | No retry endpoint; `PhotoOcrWorker` marks jobs Failed. |
| Runner reports a missing photo tag | Disputes need a matched (searchable) photo, so a photo without the runner's BIB cannot be reported. |
| Manager suspends accounts | Lock/unlock/delete users are `AdminOnly` (`/api/v1/iam/admin`). Team decision so far: Admin does account CRUD; confirm who suspends accounts. |
| Manager reviews flagged public content | Runner reports (`event_reports`) cover events only; no flagging of photos or other public content. |
| Admin statistics for a selected month (monthly revenue, events created that month) | `AdminDashboardQuery` has no month parameter. |
| Prize payouts (2026-12-05) | Done on `feature/event-prizes` (see "Prizes and prize payouts"). Not covered: admin-fe audit labels and Manager approval modal (still reads the removed `rewards`), runner_mobile, RFID/simulation finishes after publication. |
| Late payment handling (document: decide before week 2) | Not handled, see proposals. |
| Daily DB + photo-metadata backup, restore demo; GitHub Actions CI/CD | Nothing in `deploy/`, no `.github/workflows`. |
| Load test (100 users, BIB search < 2 s), OCR evaluation report | Not in repo (deliverables, not code). |

Out of scope by team decision: SOS/emergency coordination (the `Emergency` module is still in the solution), contingency plans, Wear OS watch app.

### Proposals waiting for a decision

- **Late PayOS payment** (paid after the slot hold expired; `PaymentCompletedEventHandler` returns early, money received with no record): A) if the distance still has capacity, reinstate the registration and continue approval/BIB; B) otherwise create a system-error refund for Manager approval (Finance flow exists). Always audit `LatePaymentReceived`. Set the PayOS link expiry equal to `SlotHeldUntilUtc`.
- **Ticket QR**: unsigned JSON `{ user_id, bib, event_id, distance }` from `RegistrationEmailTemplates.BuildQrJson`; check-in requires `event_id` to match, finds by `bib`, else `user_id`; `distance` is unused. Ticket code `RD-{eventId:N}-{bib}-{userId:N}` (≤ 80 chars) is shown separately. The email QR image is rendered by api.qrserver.com (a third party sees the payload). Proposal: HMAC-signed payload like the staff check-in QR and server-side QR rendering.
- **Broom wagon per distance**: station `duty:broom:{distanceId}` so checkpoints shared by two distances do not DNF the other distance.
- **Suspension message**: guards on a Manager-suspended event still say "Gói tổ chức đã hết hạn"; use a suspension-specific message.
- **Admin and cut-off API**: `OrganizerOrRaceStaff` still lets Admin call `/race-monitoring/cutoff-warnings*` although admin-fe removed the page.
- **Who decided**: suspension/appeal/report DTOs carry times only; showing Manager names needs an Iam user lookup contract.

### Known limits of the 2026-11-29 features

- Broom DNF cannot be undone (domain rule); a scan uploaded after the sweep does not bring the runner back. Runners never marked Running (no start read) are not touched.
- Any logged-in user can file a wrong-tag or removal dispute on any searchable photo (no check that their BIB is on it).
- StaffMobile changes (kit pickup, broom toast) were not run through `flutter analyze` / `flutter test`.
- runner_mobile has no photo removal request or event report (UserWeb only).
- Postgres-only queries (ILIKE with escape, filtered unique indexes) in `StaffIncidentStore`, `EventReportRepository`, `EventSuspensionRepository` were checked by hand against Postgres 16; no automated test.

### Next tasks (suggested order)

1. Decide and build late payment handling (A + B).
2. CSV timing import with organizer review.
3. Lost-QR recovery and BIB replacement request → organizer approval → audit.
4. Signed ticket QR.
5. Photo-use consent at registration; missing-tag report for photos.
6. OCR retry endpoint + photographer button.
7. Admin dashboard month filter (revenue, events created).
8. Decide account suspension owner (Admin vs Manager) and content flagging.
9. Backup/restore script, GitHub Actions CI.
10. runner_mobile parity (photo removal, event report), `flutter analyze/test` for StaffMobile.
11. Load test, OCR evaluation, system/user documentation.
