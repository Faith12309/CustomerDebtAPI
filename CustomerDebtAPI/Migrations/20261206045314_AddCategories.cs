using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CustomerDebtAPI.Migrations
{
    /// <inheritdoc />
    public partial class AddCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Categories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Categories", x => x.Id);
                });

            // Copy the categories the products already use, so the dropdown is not empty.
            // "snacks" and "Snacks" count as one category.
            migrationBuilder.Sql(
                "INSERT INTO Categories (Name) " +
                "SELECT MIN(Category) FROM Products " +
                "WHERE LTRIM(RTRIM(Category)) <> '' " +
                "GROUP BY LOWER(Category)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Categories");
        }
    }
}
