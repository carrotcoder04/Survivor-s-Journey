using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SurvivorJourney.Backend.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialMySqlPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "rooms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    RoomCode = table.Column<string>(type: "varchar(6)", maxLength: 6, nullable: false),
                    PlayFabSessionId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CreatorUserId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    HostingMode = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    ServerAllocationId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PlayFabRegion = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PhotonRegion = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ServerCallbackTokenHash = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    Status = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    MaxPlayers = table.Column<int>(type: "int", nullable: false),
                    PlayFabServerId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    PlayFabVmId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    ServerPublicIp = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    ServerPort = table.Column<int>(type: "int", nullable: true),
                    FailureReason = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ReadyAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    MatchStartedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    EndedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rooms", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "matches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    RoomId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Result = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    ServerId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_matches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_matches_rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "room_players",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    RoomId = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    DisplayName = table.Column<string>(type: "varchar(31)", maxLength: 31, nullable: false),
                    JoinedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    LeftAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_room_players", x => x.Id);
                    table.ForeignKey(
                        name: "FK_room_players_rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "server_allocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    RoomId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Provider = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    ProviderSessionId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    State = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_server_allocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_server_allocations_rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_matches_RoomId_StartedAt",
                table: "matches",
                columns: new[] { "RoomId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_room_players_RoomId_LeftAt",
                table: "room_players",
                columns: new[] { "RoomId", "LeftAt" });

            migrationBuilder.CreateIndex(
                name: "IX_room_players_RoomId_UserId",
                table: "room_players",
                columns: new[] { "RoomId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rooms_PlayFabSessionId",
                table: "rooms",
                column: "PlayFabSessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rooms_RoomCode",
                table: "rooms",
                column: "RoomCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rooms_ServerAllocationId",
                table: "rooms",
                column: "ServerAllocationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rooms_Status_UpdatedAt",
                table: "rooms",
                columns: new[] { "Status", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_server_allocations_ProviderSessionId",
                table: "server_allocations",
                column: "ProviderSessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_server_allocations_RoomId_State",
                table: "server_allocations",
                columns: new[] { "RoomId", "State" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "matches");

            migrationBuilder.DropTable(
                name: "room_players");

            migrationBuilder.DropTable(
                name: "server_allocations");

            migrationBuilder.DropTable(
                name: "rooms");
        }
    }
}
