using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskReviewerAndNotificationReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ReviewerId",
                table: "Tasks",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "TaskNotifications",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_ReviewerId",
                table: "Tasks",
                column: "ReviewerId");

            migrationBuilder.AddForeignKey(
                name: "FK_Tasks_Users_ReviewerId",
                table: "Tasks",
                column: "ReviewerId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Tasks_Users_ReviewerId",
                table: "Tasks");

            migrationBuilder.DropIndex(
                name: "IX_Tasks_ReviewerId",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "ReviewerId",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "TaskNotifications");
        }
    }
}
