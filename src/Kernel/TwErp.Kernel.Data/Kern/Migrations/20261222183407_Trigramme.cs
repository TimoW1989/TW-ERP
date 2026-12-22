using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kernel.Data.Kern.Migrations
{
    /// <inheritdoc />
    public partial class Trigramme : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Trigramm-Index der Suchspalten (Suchspalte.cs). pg_trgm ist eine vertrauenswürdige Erweiterung (trusted, liegt PostgreSQL bei):
            // der Eigentümer der Datenbank darf sie ohne Superuser anlegen, geprüft in PostgresEchtTests. Sie gehört der ganzen Datenbank,
            // deshalb hier im Kern (läuft vor allen Modulen) und mit Sperre: parallele Testläufe legen sonst gleichzeitig an.
            migrationBuilder.Sql("SELECT pg_advisory_xact_lock(hashtext('twerp.pg_trgm')); CREATE EXTENSION IF NOT EXISTS pg_trgm WITH SCHEMA public;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Bleibt stehen: andere Schemas derselben Datenbank können sie nutzen.
        }
    }
}
