using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LibreKO.Common.Migrations
{
    /// <inheritdoc />
    public partial class AddCharacterGameMaster : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsGameMaster",
                table: "Characters",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(
                "UPDATE `Characters` c JOIN `Accounts` a ON a.`Id` = c.`AccountId` "
                + "SET c.`IsGameMaster` = 1 WHERE a.`Authority` = 'GameMaster';");
            migrationBuilder.Sql("UPDATE `Accounts` SET `Authority` = 'Normal' WHERE `Authority` = 'GameMaster';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE `Accounts` a JOIN `Characters` c ON c.`AccountId` = a.`Id` "
                + "SET a.`Authority` = 'GameMaster' WHERE c.`IsGameMaster` = 1;");

            migrationBuilder.DropColumn(
                name: "IsGameMaster",
                table: "Characters");
        }
    }
}
