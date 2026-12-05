using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CustomerDebtAPI.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerArchiveAndIdVerified : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "IdVerifiedAt",
                table: "Customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdVerifiedBy",
                table: "Customers",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IdVerifiedAt",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "IdVerifiedBy",
                table: "Customers");
        }
    }
}
