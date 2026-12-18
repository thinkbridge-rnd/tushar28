using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuotesApi.Migrations
{
    /// <inheritdoc />
    public partial class AddQuotesAuthorIdCreatedAtIndex : Migration
    {
        // Day 11 fix. EF also generated DropIndex("IX_Quotes_AuthorId") in Up and
        // CreateIndex of it in Down, because the model snapshot still has that
        // convention index. InitialCreate never created it, so both are removed:
        // this migration only adds the composite index, and Down only drops it.

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Quotes_AuthorId_CreatedAt",
                table: "Quotes",
                columns: new[] { "AuthorId", "CreatedAt" },
                descending: new[] { false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Quotes_AuthorId_CreatedAt",
                table: "Quotes");
        }
    }
}
