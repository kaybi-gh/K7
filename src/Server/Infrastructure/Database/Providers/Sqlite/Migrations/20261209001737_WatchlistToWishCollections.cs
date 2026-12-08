using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261209001737_WatchlistToWishCollections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsDefault",
            table: "Collections",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "IsHidden",
            table: "Collections",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "Kind",
            table: "Collections",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        // Sqlite changes a column by rebuilding its table, and an AlterColumn does that after
        // everything else in the migration: the titles moved below have no media, so the table
        // is rebuilt here, by hand, before they are written.
        migrationBuilder.Sql(@"CREATE TABLE ""ef_temp_CollectionItems"" (
    ""Id"" TEXT NOT NULL CONSTRAINT ""PK_CollectionItems"" PRIMARY KEY,
    ""CollectionId"" TEXT NOT NULL,
    ""MediaId"" TEXT NULL,
    ""Order"" INTEGER NOT NULL,
    CONSTRAINT ""FK_CollectionItems_Collections_CollectionId"" FOREIGN KEY (""CollectionId"") REFERENCES ""Collections"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_CollectionItems_Medias_MediaId"" FOREIGN KEY (""MediaId"") REFERENCES ""Medias"" (""Id"") ON DELETE CASCADE
);");

        migrationBuilder.Sql(@"INSERT INTO ""ef_temp_CollectionItems"" (""Id"", ""CollectionId"", ""MediaId"", ""Order"")
SELECT ""Id"", ""CollectionId"", ""MediaId"", ""Order""
FROM ""CollectionItems"";");

        migrationBuilder.Sql(@"DROP TABLE ""CollectionItems"";");

        migrationBuilder.Sql(@"ALTER TABLE ""ef_temp_CollectionItems"" RENAME TO ""CollectionItems"";");

        migrationBuilder.Sql(@"CREATE INDEX ""IX_CollectionItems_CollectionId"" ON ""CollectionItems"" (""CollectionId"");");

        migrationBuilder.Sql(@"CREATE INDEX ""IX_CollectionItems_MediaId"" ON ""CollectionItems"" (""MediaId"");");

        migrationBuilder.AddColumn<string>(
            name: "AddedAt",
            table: "CollectionItems",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "AnnouncedAt",
            table: "CollectionItems",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ExternalId",
            table: "CollectionItems",
            type: "TEXT",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "ExternalMediaType",
            table: "CollectionItems",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ExternalPosterUrl",
            table: "CollectionItems",
            type: "TEXT",
            maxLength: 1000,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ExternalSubtitle",
            table: "CollectionItems",
            type: "TEXT",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ExternalTitle",
            table: "CollectionItems",
            type: "TEXT",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "ExternalYear",
            table: "CollectionItems",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ProviderName",
            table: "CollectionItems",
            type: "TEXT",
            maxLength: 50,
            nullable: true);

        // Each media once per collection, before the unique index says so.
        migrationBuilder.Sql(@"DELETE FROM ""CollectionItems""
WHERE ""MediaId"" IS NOT NULL
  AND EXISTS (
    SELECT 1 FROM ""CollectionItems"" AS other
    WHERE other.""CollectionId"" = ""CollectionItems"".""CollectionId""
      AND other.""MediaId"" = ""CollectionItems"".""MediaId""
      AND (other.""Order"" < ""CollectionItems"".""Order""
        OR (other.""Order"" = ""CollectionItems"".""Order"" AND other.""Id"" < ""CollectionItems"".""Id"")));");

        migrationBuilder.CreateIndex(
            name: "IX_Collections_DefaultWishes",
            table: "Collections",
            column: "UserId",
            unique: true,
            filter: "\"IsDefault\"");

        migrationBuilder.CreateIndex(
            name: "IX_CollectionItems_CollectionId_MediaId",
            table: "CollectionItems",
            columns: new[] { "CollectionId", "MediaId" },
            unique: true,
            filter: "\"MediaId\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CollectionItems_CollectionId_Title",
            table: "CollectionItems",
            columns: new[] { "CollectionId", "ProviderName", "ExternalId", "ExternalMediaType" },
            unique: true,
            filter: "\"ExternalId\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CollectionItems_Title",
            table: "CollectionItems",
            columns: new[] { "ProviderName", "ExternalId", "ExternalMediaType" },
            filter: "\"ExternalId\" IS NOT NULL");

        // The watchlist of each account becomes its default wish collection, in the order
        // the titles were added, with what was already announced.
        migrationBuilder.Sql(@"INSERT INTO ""Collections"" (""Id"", ""Title"", ""IsPublic"", ""VisibilityScope"", ""OrderBy"", ""OrderDescending"", ""UserId"", ""Kind"", ""IsDefault"", ""IsHidden"", ""Created"", ""LastModified"")
SELECT upper(hex(randomblob(4))) || '-' || upper(hex(randomblob(2))) || '-4' || substr(upper(hex(randomblob(2))), 2) || '-' || substr('89AB', 1 + (abs(random()) % 4), 1) || substr(upper(hex(randomblob(2))), 2) || '-' || upper(hex(randomblob(6))), 'My wishes', 0, 0, 1, 1, w.""UserId"", 1, 1, 0, MIN(w.""Created""), MIN(w.""Created"")
FROM ""WatchlistItems"" AS w
GROUP BY w.""UserId"";");

        migrationBuilder.Sql(@"INSERT INTO ""CollectionItems"" (""Id"", ""CollectionId"", ""MediaId"", ""Order"", ""AddedAt"", ""ProviderName"", ""ExternalId"", ""ExternalMediaType"", ""ExternalTitle"", ""ExternalYear"", ""ExternalPosterUrl"", ""ExternalSubtitle"", ""AnnouncedAt"")
SELECT w.""Id"", c.""Id"", NULL, (ROW_NUMBER() OVER (PARTITION BY w.""UserId"" ORDER BY w.""AddedAt"", w.""Id"") - 1), w.""AddedAt"", w.""ProviderName"", w.""ExternalId"", w.""MediaType"", w.""Title"", w.""ReleaseYear"", w.""PosterUrl"", w.""Subtitle"", w.""AnnouncedAt""
FROM ""WatchlistItems"" AS w
INNER JOIN ""Collections"" AS c ON c.""UserId"" = w.""UserId"" AND c.""IsDefault"" = 1 AND c.""Kind"" = 1;");

        migrationBuilder.DropTable(
            name: "WatchlistItems");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WatchlistItems",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                AddedAt = table.Column<string>(type: "TEXT", nullable: false),
                AnnouncedAt = table.Column<string>(type: "TEXT", nullable: true),
                Created = table.Column<string>(type: "TEXT", nullable: false),
                CreatedBy = table.Column<string>(type: "TEXT", nullable: true),
                ExternalId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                LastModified = table.Column<string>(type: "TEXT", nullable: false),
                LastModifiedBy = table.Column<string>(type: "TEXT", nullable: true),
                MediaType = table.Column<int>(type: "INTEGER", nullable: false),
                PosterUrl = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                ProviderName = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                ReleaseYear = table.Column<int>(type: "INTEGER", nullable: true),
                Subtitle = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WatchlistItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_WatchlistItems_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_WatchlistItems_Title",
            table: "WatchlistItems",
            columns: new[] { "ProviderName", "ExternalId", "MediaType" });

        migrationBuilder.CreateIndex(
            name: "IX_WatchlistItems_UserId_Title",
            table: "WatchlistItems",
            columns: new[] { "UserId", "ProviderName", "ExternalId", "MediaType" },
            unique: true);

        // The titles of every wish collection go back to the watchlist of their owner, once
        // per title; the wish collections stay as plain collections of their media.
        migrationBuilder.Sql(@"INSERT INTO ""WatchlistItems"" (""Id"", ""UserId"", ""ProviderName"", ""ExternalId"", ""MediaType"", ""Title"", ""ReleaseYear"", ""PosterUrl"", ""Subtitle"", ""AddedAt"", ""AnnouncedAt"", ""Created"", ""LastModified"")
SELECT i.""Id"", c.""UserId"", i.""ProviderName"", i.""ExternalId"", i.""ExternalMediaType"", COALESCE(i.""ExternalTitle"", ''), i.""ExternalYear"", i.""ExternalPosterUrl"", i.""ExternalSubtitle"",
       COALESCE(i.""AddedAt"", c.""Created""), i.""AnnouncedAt"", COALESCE(i.""AddedAt"", c.""Created""), COALESCE(i.""AddedAt"", c.""Created"")
FROM ""CollectionItems"" AS i
INNER JOIN ""Collections"" AS c ON c.""Id"" = i.""CollectionId""
WHERE c.""Kind"" = 1
  AND c.""UserId"" IS NOT NULL
  AND i.""ProviderName"" IS NOT NULL
  AND i.""ExternalId"" IS NOT NULL
  AND i.""ExternalMediaType"" IS NOT NULL
  AND i.""Id"" = (
    SELECT i2.""Id"" FROM ""CollectionItems"" AS i2
    INNER JOIN ""Collections"" AS c2 ON c2.""Id"" = i2.""CollectionId""
    WHERE c2.""Kind"" = 1
      AND c2.""UserId"" = c.""UserId""
      AND i2.""ProviderName"" = i.""ProviderName""
      AND i2.""ExternalId"" = i.""ExternalId""
      AND i2.""ExternalMediaType"" = i.""ExternalMediaType""
    ORDER BY i2.""AddedAt"", i2.""Id""
    LIMIT 1);");

        migrationBuilder.Sql(@"DELETE FROM ""CollectionItems"" WHERE ""MediaId"" IS NULL;");

        migrationBuilder.DropIndex(
            name: "IX_Collections_DefaultWishes",
            table: "Collections");

        migrationBuilder.DropIndex(
            name: "IX_CollectionItems_CollectionId_MediaId",
            table: "CollectionItems");

        migrationBuilder.DropIndex(
            name: "IX_CollectionItems_CollectionId_Title",
            table: "CollectionItems");

        migrationBuilder.DropIndex(
            name: "IX_CollectionItems_Title",
            table: "CollectionItems");

        migrationBuilder.DropColumn(
            name: "IsDefault",
            table: "Collections");

        migrationBuilder.DropColumn(
            name: "IsHidden",
            table: "Collections");

        migrationBuilder.DropColumn(
            name: "Kind",
            table: "Collections");

        migrationBuilder.DropColumn(
            name: "AddedAt",
            table: "CollectionItems");

        migrationBuilder.DropColumn(
            name: "AnnouncedAt",
            table: "CollectionItems");

        migrationBuilder.DropColumn(
            name: "ExternalId",
            table: "CollectionItems");

        migrationBuilder.DropColumn(
            name: "ExternalMediaType",
            table: "CollectionItems");

        migrationBuilder.DropColumn(
            name: "ExternalPosterUrl",
            table: "CollectionItems");

        migrationBuilder.DropColumn(
            name: "ExternalSubtitle",
            table: "CollectionItems");

        migrationBuilder.DropColumn(
            name: "ExternalTitle",
            table: "CollectionItems");

        migrationBuilder.DropColumn(
            name: "ExternalYear",
            table: "CollectionItems");

        migrationBuilder.DropColumn(
            name: "ProviderName",
            table: "CollectionItems");

        migrationBuilder.AlterColumn<Guid>(
            name: "MediaId",
            table: "CollectionItems",
            type: "TEXT",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "TEXT",
            oldNullable: true);
    }
}
