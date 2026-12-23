using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using Zbir.Infrastructure.Persistence;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(ZbirDbContext))]
    [Migration("20261223163634_AddLedger")]
    partial class AddLedger
    {
        protected override void BuildTargetModel(ModelBuilder modelBuilder)
        {
#pragma warning disable 612, 618
            modelBuilder
                .HasAnnotation("ProductVersion", "10.0.16")
                .HasAnnotation("Relational:MaxIdentifierLength", 63);

            NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

            modelBuilder.Entity("Zbir.Domain.Games.Attendance", b =>
                {
                    b.Property<Guid>("GameId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("MemberId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("ConfirmedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.HasKey("GameId", "MemberId");

                    b.HasIndex("GroupId", "GameId");

                    b.HasIndex("GroupId", "MemberId");

                    b.ToTable("Attendances", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Games.Game", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("StartsAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.ToTable("Games");
                });

            modelBuilder.Entity("Zbir.Domain.Games.Goal", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<TimeSpan?>("Elapsed")
                        .HasColumnType("interval");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("MatchId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("MemberId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("GroupId", "MatchId");

                    b.HasIndex("MatchId", "MemberId");

                    b.ToTable("Goals", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Games.Match", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<TimeSpan?>("Duration")
                        .HasColumnType("interval");

                    b.Property<Guid>("FirstTeamId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("GameId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<bool>("IsFinished")
                        .HasColumnType("boolean");

                    b.Property<int>("Number")
                        .HasColumnType("integer");

                    b.Property<Guid>("SecondTeamId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset?>("StartedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("GameId")
                        .IsUnique()
                        .HasDatabaseName("IX_Matches_GameId_InProgress")
                        .HasFilter("NOT \"IsFinished\"");

                    b.HasIndex("GameId", "Number")
                        .IsUnique();

                    b.HasIndex("GroupId", "GameId", "FirstTeamId");

                    b.HasIndex("GroupId", "GameId", "SecondTeamId");

                    b.ToTable("Matches", null, t =>
                        {
                            t.HasCheckConstraint("CK_Matches_DifferentTeams", "\"FirstTeamId\" <> \"SecondTeamId\"");
                        });
                });

            modelBuilder.Entity("Zbir.Domain.Games.MatchPlayer", b =>
                {
                    b.Property<Guid>("MatchId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("MemberId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<int>("Side")
                        .HasColumnType("integer");

                    b.HasKey("MatchId", "MemberId");

                    b.HasIndex("GroupId", "MatchId");

                    b.HasIndex("GroupId", "MemberId");

                    b.ToTable("MatchPlayers", null, t =>
                        {
                            t.HasCheckConstraint("CK_MatchPlayers_Side", "\"Side\" IN (1, 2)");
                        });
                });

            modelBuilder.Entity("Zbir.Domain.Games.Team", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<Guid>("GameId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<int>("Number")
                        .HasColumnType("integer");

                    b.HasKey("Id");

                    b.HasIndex("GameId", "Number")
                        .IsUnique();

                    b.ToTable("Teams", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Games.TeamPlayer", b =>
                {
                    b.Property<Guid>("GameId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("MemberId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("TeamId")
                        .HasColumnType("uuid");

                    b.HasKey("GameId", "MemberId");

                    b.HasIndex("GroupId", "MemberId");

                    b.HasIndex("GroupId", "GameId", "TeamId");

                    b.ToTable("TeamPlayers", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Groups.Group", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.HasKey("Id");

                    b.ToTable("Groups");
                });

            modelBuilder.Entity("Zbir.Domain.Groups.Member", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("DisplayName")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.ToTable("Members");
                });

            modelBuilder.Entity("Zbir.Domain.Ledger.LedgerEntry", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<long>("AmountKopecks")
                        .HasColumnType("bigint");

                    b.Property<DateTimeOffset>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<int>("Kind")
                        .HasColumnType("integer");

                    b.Property<Guid>("MemberId")
                        .HasColumnType("uuid");

                    b.Property<Guid?>("ReversedEntryId")
                        .HasColumnType("uuid");

                    b.HasKey("Id");

                    b.HasIndex("ReversedEntryId")
                        .IsUnique();

                    b.HasIndex("GroupId", "MemberId", "ReversedEntryId");

                    b.ToTable("LedgerEntries", null, t =>
                        {
                            t.HasCheckConstraint("CK_LedgerEntries_Amount", "(\"Kind\" = 1 AND \"AmountKopecks\" < 0 AND \"ReversedEntryId\" IS NULL) OR (\"Kind\" = 2 AND \"AmountKopecks\" > 0 AND \"ReversedEntryId\" IS NULL) OR (\"Kind\" = 3 AND \"AmountKopecks\" <> 0 AND \"ReversedEntryId\" IS NOT NULL)");
                        });
                });

            modelBuilder.Entity("Zbir.Domain.Games.Attendance", b =>
                {
                    b.HasOne("Zbir.Domain.Games.Game", null)
                        .WithMany("Attendances")
                        .HasForeignKey("GroupId", "GameId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("Zbir.Domain.Groups.Member", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "MemberId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Games.Game", b =>
                {
                    b.HasOne("Zbir.Domain.Groups.Group", null)
                        .WithMany()
                        .HasForeignKey("GroupId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Games.Goal", b =>
                {
                    b.HasOne("Zbir.Domain.Games.Match", null)
                        .WithMany("Goals")
                        .HasForeignKey("GroupId", "MatchId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("Zbir.Domain.Games.MatchPlayer", null)
                        .WithMany()
                        .HasForeignKey("MatchId", "MemberId")
                        .OnDelete(DeleteBehavior.NoAction)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Games.Match", b =>
                {
                    b.HasOne("Zbir.Domain.Games.Game", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "GameId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("Zbir.Domain.Games.Team", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "GameId", "FirstTeamId")
                        .HasPrincipalKey("GroupId", "GameId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("Zbir.Domain.Games.Team", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "GameId", "SecondTeamId")
                        .HasPrincipalKey("GroupId", "GameId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Games.MatchPlayer", b =>
                {
                    b.HasOne("Zbir.Domain.Games.Match", null)
                        .WithMany("Players")
                        .HasForeignKey("GroupId", "MatchId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("Zbir.Domain.Groups.Member", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "MemberId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Games.Team", b =>
                {
                    b.HasOne("Zbir.Domain.Games.Game", null)
                        .WithMany("Teams")
                        .HasForeignKey("GroupId", "GameId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Games.TeamPlayer", b =>
                {
                    b.HasOne("Zbir.Domain.Games.Game", null)
                        .WithMany("Players")
                        .HasForeignKey("GroupId", "GameId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("Zbir.Domain.Groups.Member", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "MemberId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("Zbir.Domain.Games.Team", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "GameId", "TeamId")
                        .HasPrincipalKey("GroupId", "GameId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Groups.Member", b =>
                {
                    b.HasOne("Zbir.Domain.Groups.Group", null)
                        .WithMany()
                        .HasForeignKey("GroupId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Ledger.LedgerEntry", b =>
                {
                    b.HasOne("Zbir.Domain.Groups.Member", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "MemberId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("Zbir.Domain.Ledger.LedgerEntry", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "MemberId", "ReversedEntryId")
                        .HasPrincipalKey("GroupId", "MemberId", "Id")
                        .OnDelete(DeleteBehavior.Restrict);
                });

            modelBuilder.Entity("Zbir.Domain.Games.Game", b =>
                {
                    b.Navigation("Attendances");

                    b.Navigation("Players");

                    b.Navigation("Teams");
                });

            modelBuilder.Entity("Zbir.Domain.Games.Match", b =>
                {
                    b.Navigation("Goals");

                    b.Navigation("Players");
                });
#pragma warning restore 612, 618
        }
    }
}
