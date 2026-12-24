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
    [Migration("20261224091607_AddMatchRecording")]
    partial class AddMatchRecording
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

                    b.Property<string>("ConnectionCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)");

                    b.Property<DateTimeOffset?>("ConnectionCodeExpiresAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTimeOffset>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<bool>("CreditsFullNameMatch")
                        .HasColumnType("boolean");

                    b.Property<long>("GamePriceKopecks")
                        .HasColumnType("bigint");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<long?>("OrganizerTelegramId")
                        .HasColumnType("bigint");

                    b.Property<long?>("TelegramChatId")
                        .HasColumnType("bigint");

                    b.HasKey("Id");

                    b.HasIndex("ConnectionCode")
                        .IsUnique();

                    b.HasIndex("TelegramChatId")
                        .IsUnique();

                    b.ToTable("Groups", null, t =>
                        {
                            t.HasCheckConstraint("CK_Groups_GamePrice", "\"GamePriceKopecks\" > 0");
                        });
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

                    b.Property<long?>("TelegramUserId")
                        .HasColumnType("bigint");

                    b.HasKey("Id");

                    b.HasIndex("GroupId", "TelegramUserId")
                        .IsUnique();

                    b.ToTable("Members");
                });

            modelBuilder.Entity("Zbir.Domain.Joining.JoinRequest", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<string>("FullName")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<Guid?>("NameConfirmationId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("RequestedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<long>("TelegramUserId")
                        .HasColumnType("bigint");

                    b.HasKey("Id");

                    b.HasIndex("NameConfirmationId")
                        .IsUnique();

                    b.HasIndex("GroupId", "TelegramUserId")
                        .IsUnique();

                    b.ToTable("JoinRequests", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Ledger.LedgerEntry", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<long>("AmountKopecks")
                        .HasColumnType("bigint");

                    b.Property<Guid?>("BankTransactionId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid?>("GameId")
                        .HasColumnType("uuid");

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

                    b.HasIndex("GroupId", "BankTransactionId");

                    b.HasIndex("GroupId", "GameId");

                    b.HasIndex("GroupId", "MemberId", "ReversedEntryId");

                    b.ToTable("LedgerEntries", null, t =>
                        {
                            t.HasCheckConstraint("CK_LedgerEntries_Amount", "(\"Kind\" = 1 AND \"AmountKopecks\" < 0 AND \"ReversedEntryId\" IS NULL) OR (\"Kind\" = 2 AND \"AmountKopecks\" > 0 AND \"ReversedEntryId\" IS NULL) OR (\"Kind\" = 3 AND \"AmountKopecks\" <> 0 AND \"ReversedEntryId\" IS NOT NULL)");

                            t.HasCheckConstraint("CK_LedgerEntries_Source", "(\"Kind\" <> 1 OR \"BankTransactionId\" IS NULL) AND (\"Kind\" <> 2 OR \"GameId\" IS NULL)");
                        });
                });

            modelBuilder.Entity("Zbir.Domain.Payments.BankTransaction", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<long>("AmountKopecks")
                        .HasColumnType("bigint");

                    b.Property<string>("Comment")
                        .HasColumnType("text");

                    b.Property<int>("CurrencyCode")
                        .HasColumnType("integer");

                    b.Property<string>("Description")
                        .HasColumnType("text");

                    b.Property<string>("ExternalId")
                        .IsRequired()
                        .HasColumnType("text");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("ImportedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTimeOffset>("OccurredAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.HasKey("Id");

                    b.HasIndex("ExternalId")
                        .IsUnique();

                    b.HasIndex("GroupId", "Status");

                    b.ToTable("BankTransactions", null, t =>
                        {
                            t.HasCheckConstraint("CK_BankTransactions_Status", "\"Status\" IN (1, 2, 3)");
                        });
                });

            modelBuilder.Entity("Zbir.Domain.Payments.JarConnection", b =>
                {
                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("CountsFrom")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTimeOffset?>("ImportedThrough")
                        .HasColumnType("timestamp with time zone");

                    b.Property<string>("JarId")
                        .IsRequired()
                        .HasColumnType("text");

                    b.Property<DateTimeOffset?>("LastImportedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("OwnerId")
                        .HasColumnType("uuid");

                    b.HasKey("GroupId");

                    b.HasIndex("JarId")
                        .IsUnique();

                    b.HasIndex("GroupId", "OwnerId");

                    b.ToTable("JarConnections", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Payments.PayerAlias", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<Guid>("BankTransactionId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("CreatedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("MemberId")
                        .HasColumnType("uuid");

                    b.Property<string>("Signature")
                        .IsRequired()
                        .HasColumnType("text");

                    b.HasKey("Id");

                    b.HasIndex("GroupId", "BankTransactionId")
                        .IsUnique();

                    b.HasIndex("GroupId", "MemberId");

                    b.ToTable("PayerAliases", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Polls.GamePoll", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<Guid>("GameId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("StartedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<int>("Status")
                        .HasColumnType("integer");

                    b.Property<string>("TelegramPollId")
                        .HasColumnType("text");

                    b.HasKey("Id");

                    b.HasIndex("TelegramPollId")
                        .IsUnique();

                    b.HasIndex("GroupId", "GameId")
                        .IsUnique();

                    b.ToTable("GamePolls", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Polls.PollSchedule", b =>
                {
                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<int>("GameDay")
                        .HasColumnType("integer");

                    b.Property<TimeOnly>("GameTime")
                        .HasColumnType("time without time zone");

                    b.Property<int>("PollDay")
                        .HasColumnType("integer");

                    b.Property<TimeOnly>("PollTime")
                        .HasColumnType("time without time zone");

                    b.HasKey("GroupId");

                    b.ToTable("PollSchedules", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Polls.PollVote", b =>
                {
                    b.Property<Guid>("GamePollId")
                        .HasColumnType("uuid");

                    b.Property<long>("TelegramUserId")
                        .HasColumnType("bigint");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("VotedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<bool>("WillCome")
                        .HasColumnType("boolean");

                    b.HasKey("GamePollId", "TelegramUserId");

                    b.HasIndex("GroupId", "GamePollId");

                    b.ToTable("PollVotes", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Recording.RecordedAction", b =>
                {
                    b.Property<Guid>("GameId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<string>("Content")
                        .IsRequired()
                        .HasColumnType("text");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<int>("Outcome")
                        .HasColumnType("integer");

                    b.Property<string>("Reason")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)");

                    b.Property<DateTimeOffset>("ReceivedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<DateTimeOffset?>("ReviewedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("SessionId")
                        .HasColumnType("uuid");

                    b.HasKey("GameId", "Id");

                    b.HasIndex("GroupId", "GameId", "SessionId");

                    b.ToTable("RecordedActions", (string)null);
                });

            modelBuilder.Entity("Zbir.Domain.Recording.RecordingSession", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset?>("EndedAt")
                        .HasColumnType("timestamp with time zone");

                    b.Property<Guid>("GameId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("GroupId")
                        .HasColumnType("uuid");

                    b.Property<Guid>("MemberId")
                        .HasColumnType("uuid");

                    b.Property<DateTimeOffset>("StartedAt")
                        .HasColumnType("timestamp with time zone");

                    b.HasKey("Id");

                    b.HasIndex("GameId")
                        .IsUnique()
                        .HasDatabaseName("IX_RecordingSessions_GameId_Active")
                        .HasFilter("\"EndedAt\" IS NULL");

                    b.HasIndex("GroupId", "MemberId");

                    b.ToTable("RecordingSessions", (string)null);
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

            modelBuilder.Entity("Zbir.Domain.Joining.JoinRequest", b =>
                {
                    b.HasOne("Zbir.Domain.Groups.Group", null)
                        .WithMany()
                        .HasForeignKey("GroupId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Ledger.LedgerEntry", b =>
                {
                    b.HasOne("Zbir.Domain.Payments.BankTransaction", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "BankTransactionId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("Zbir.Domain.Games.Game", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "GameId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict);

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

            modelBuilder.Entity("Zbir.Domain.Payments.BankTransaction", b =>
                {
                    b.HasOne("Zbir.Domain.Groups.Group", null)
                        .WithMany()
                        .HasForeignKey("GroupId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Payments.JarConnection", b =>
                {
                    b.HasOne("Zbir.Domain.Groups.Member", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "OwnerId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Payments.PayerAlias", b =>
                {
                    b.HasOne("Zbir.Domain.Payments.BankTransaction", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "BankTransactionId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("Zbir.Domain.Groups.Member", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "MemberId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Polls.GamePoll", b =>
                {
                    b.HasOne("Zbir.Domain.Games.Game", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "GameId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Polls.PollSchedule", b =>
                {
                    b.HasOne("Zbir.Domain.Groups.Group", null)
                        .WithOne()
                        .HasForeignKey("Zbir.Domain.Polls.PollSchedule", "GroupId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Polls.PollVote", b =>
                {
                    b.HasOne("Zbir.Domain.Polls.GamePoll", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "GamePollId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Recording.RecordedAction", b =>
                {
                    b.HasOne("Zbir.Domain.Recording.RecordingSession", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "GameId", "SessionId")
                        .HasPrincipalKey("GroupId", "GameId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("Zbir.Domain.Recording.RecordingSession", b =>
                {
                    b.HasOne("Zbir.Domain.Games.Game", null)
                        .WithMany()
                        .HasForeignKey("GroupId", "GameId")
                        .HasPrincipalKey("GroupId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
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
