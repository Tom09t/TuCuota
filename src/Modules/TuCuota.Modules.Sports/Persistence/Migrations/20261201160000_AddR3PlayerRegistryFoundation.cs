using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace TuCuota.Modules.Sports.Persistence.Migrations;

[DbContext(typeof(SportsDbContext))]
[Migration("20261201160000_AddR3PlayerRegistryFoundation")]
public sealed class AddR3PlayerRegistryFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE SCHEMA IF NOT EXISTS sports;
        CREATE TABLE sports.players (
            "Id" uuid PRIMARY KEY,
            "NormalizedDni" varchar(32) NOT NULL,
            "CreatedAt" timestamptz NOT NULL,
            CONSTRAINT "AK_players_NormalizedDni" UNIQUE ("NormalizedDni")
        );
        CREATE TABLE sports.player_profiles (
            "Id" uuid PRIMARY KEY,
            "ClubId" uuid NOT NULL,
            "PlayerId" uuid NOT NULL REFERENCES sports.players("Id") ON DELETE RESTRICT,
            "FirstName" varchar(200) NOT NULL,
            "LastName" varchar(200) NOT NULL,
            "BirthDate" date NULL,
            "Phone" varchar(100) NULL,
            "Email" varchar(320) NULL,
            "GuardianName" varchar(200) NULL,
            "IsActive" boolean NOT NULL,
            "CreatedAt" timestamptz NOT NULL,
            "UpdatedAt" timestamptz NOT NULL,
            CONSTRAINT "AK_player_profiles_ClubId_Id" UNIQUE ("ClubId", "Id"),
            CONSTRAINT "AK_player_profiles_ClubId_PlayerId" UNIQUE ("ClubId", "PlayerId"),
            CONSTRAINT ck_player_profiles_club_id CHECK ("ClubId" <> '00000000-0000-0000-0000-000000000000'::uuid)
        );
        CREATE TABLE sports.categories (
            "Id" uuid PRIMARY KEY,
            "ClubId" uuid NOT NULL,
            "DisciplineId" uuid NOT NULL,
            "Name" varchar(200) NOT NULL,
            "IsActive" boolean NOT NULL,
            "CreatedAt" timestamptz NOT NULL,
            "UpdatedAt" timestamptz NOT NULL,
            CONSTRAINT "AK_categories_ClubId_DisciplineId_Id" UNIQUE ("ClubId", "DisciplineId", "Id"),
            CONSTRAINT ck_categories_scope CHECK ("ClubId" <> '00000000-0000-0000-0000-000000000000'::uuid AND "DisciplineId" <> '00000000-0000-0000-0000-000000000000'::uuid)
        );
        CREATE INDEX "IX_categories_ClubId_DisciplineId_IsActive" ON sports.categories("ClubId", "DisciplineId", "IsActive");
        CREATE TABLE sports.enrollments (
            "Id" uuid PRIMARY KEY,
            "ClubId" uuid NOT NULL,
            "DisciplineId" uuid NOT NULL,
            "ProfileId" uuid NOT NULL,
            "CategoryId" uuid NOT NULL,
            "IsActive" boolean NOT NULL,
            "CreatedAt" timestamptz NOT NULL,
            "InactivatedAt" timestamptz NULL,
            CONSTRAINT "AK_enrollments_ClubId_DisciplineId_ProfileId" UNIQUE ("ClubId", "DisciplineId", "ProfileId"),
            CONSTRAINT "FK_enrollments_profiles" FOREIGN KEY ("ClubId", "ProfileId") REFERENCES sports.player_profiles("ClubId", "Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_enrollments_categories" FOREIGN KEY ("ClubId", "DisciplineId", "CategoryId") REFERENCES sports.categories("ClubId", "DisciplineId", "Id") ON DELETE RESTRICT,
            CONSTRAINT ck_enrollments_scope CHECK ("ClubId" <> '00000000-0000-0000-0000-000000000000'::uuid AND "DisciplineId" <> '00000000-0000-0000-0000-000000000000'::uuid)
        );
        CREATE TABLE sports.audit_events (
            "AuditId" uuid PRIMARY KEY,
            "OccurredAt" timestamptz NOT NULL,
            "ClubId" uuid NOT NULL,
            "DisciplineId" uuid NOT NULL,
            "ActorId" varchar(200) NOT NULL,
            "ActorType" varchar(100) NOT NULL,
            "SessionId" varchar(200) NULL,
            "Action" varchar(200) NOT NULL,
            "ResourceType" varchar(100) NOT NULL,
            "ResourceId" varchar(200) NOT NULL,
            "Result" varchar(100) NOT NULL,
            "NewValues" jsonb NOT NULL,
            "CorrelationId" varchar(64) NOT NULL,
            "SchemaVersion" integer NOT NULL CHECK ("SchemaVersion" > 0),
            CONSTRAINT ck_sports_audit_scope CHECK ("ClubId" <> '00000000-0000-0000-0000-000000000000'::uuid AND "DisciplineId" <> '00000000-0000-0000-0000-000000000000'::uuid)
        );
        CREATE INDEX "IX_sports_audit_scope" ON sports.audit_events("ClubId", "DisciplineId", "OccurredAt");

        ALTER TABLE sports.player_profiles ENABLE ROW LEVEL SECURITY; ALTER TABLE sports.player_profiles FORCE ROW LEVEL SECURITY;
        ALTER TABLE sports.categories ENABLE ROW LEVEL SECURITY; ALTER TABLE sports.categories FORCE ROW LEVEL SECURITY;
        ALTER TABLE sports.enrollments ENABLE ROW LEVEL SECURITY; ALTER TABLE sports.enrollments FORCE ROW LEVEL SECURITY;
        ALTER TABLE sports.audit_events ENABLE ROW LEVEL SECURITY; ALTER TABLE sports.audit_events FORCE ROW LEVEL SECURITY;
        CREATE POLICY sports_profiles_tenant ON sports.player_profiles USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
        CREATE POLICY sports_categories_scope ON sports.categories USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
        CREATE POLICY sports_enrollments_scope ON sports.enrollments USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
        CREATE POLICY sports_audit_scope ON sports.audit_events USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));

        CREATE OR REPLACE FUNCTION sports.reject_audit_mutation() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'sports audit events are append-only'; END $$;
        CREATE TRIGGER sports_audit_immutable BEFORE UPDATE OR DELETE ON sports.audit_events FOR EACH ROW EXECUTE FUNCTION sports.reject_audit_mutation();
        DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
            GRANT USAGE ON SCHEMA sports TO tucuota_app;
            GRANT SELECT, INSERT ON sports.players, sports.player_profiles, sports.categories, sports.enrollments, sports.audit_events TO tucuota_app;
        END IF; END $$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP SCHEMA IF EXISTS sports CASCADE;");
}
