using System.Text;
using Microsoft.EntityFrameworkCore;
using Application.Manager.Api.Accounts;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// Everything the manager keeps in the database: accounts and their stats. Tables and columns are snake_case. The model only uses plain
/// types, so the same model runs on Postgres (migrations in <c>Persistence/Migrations</c>) and, for the tests, on SQLite.
/// Times are kept in UTC: Postgres timestamptz refuses any other offset.
/// </summary>
public sealed class SnakeDbContext(DbContextOptions<SnakeDbContext> options) : DbContext(options)
{
    public const int MaxName = 64;

    public DbSet<AccountRow> Accounts => Set<AccountRow>();

    public DbSet<DeviceRow> Devices => Set<DeviceRow>();

    public DbSet<ExternalLoginRow> ExternalLogins => Set<ExternalLoginRow>();

    public DbSet<ScoreRow> Scores => Set<ScoreRow>();

    public DbSet<StatsHeadRow> StatsHeads => Set<StatsHeadRow>();

    public DbSet<StatValueRow> StatValues => Set<StatValueRow>();

    public DbSet<AppliedReportRow> AppliedReports => Set<AppliedReportRow>();

    public DbSet<GameplaySettingsRow> GameplaySettings => Set<GameplaySettingsRow>();

    public DbSet<GameplaySectionRow> GameplaySections => Set<GameplaySectionRow>();

    public DbSet<GameplayPresetRow> GameplayPresets => Set<GameplayPresetRow>();

    public DbSet<PerkRow> Perks => Set<PerkRow>();

    public DbSet<PerkEffectRow> PerkEffects => Set<PerkEffectRow>();

    public DbSet<PerkTierRow> PerkTiers => Set<PerkTierRow>();

    public DbSet<PerkRoomRow> PerkRooms => Set<PerkRoomRow>();

    public DbSet<PrizeRow> Prizes => Set<PrizeRow>();

    public DbSet<PrizeRoomRow> PrizeRooms => Set<PrizeRoomRow>();

    public DbSet<RewardRow> Rewards => Set<RewardRow>();

    public DbSet<PrizeRewardRow> PrizeRewards => Set<PrizeRewardRow>();

    public DbSet<WorldEventRewardRow> WorldEventRewards => Set<WorldEventRewardRow>();

    public DbSet<LightningEventRow> LightningEvents => Set<LightningEventRow>();

    public DbSet<MeteorEventRow> MeteorEvents => Set<MeteorEventRow>();

    public DbSet<ZoneEventRow> ZoneEvents => Set<ZoneEventRow>();

    public DbSet<FruitShowerEventRow> FruitShowerEvents => Set<FruitShowerEventRow>();

    public DbSet<BountyEventRow> BountyEvents => Set<BountyEventRow>();

    public DbSet<MineFieldEventRow> MineFieldEvents => Set<MineFieldEventRow>();

    public DbSet<SugarRushEventRow> SugarRushEvents => Set<SugarRushEventRow>();

    public DbSet<MazeEventRow> MazeEvents => Set<MazeEventRow>();

    public DbSet<VaultEventRow> VaultEvents => Set<VaultEventRow>();

    public DbSet<BossRow> Bosses => Set<BossRow>();

    public DbSet<WorldEventRoomRow> WorldEventRooms => Set<WorldEventRoomRow>();

    public DbSet<RoleRow> Roles => Set<RoleRow>();

    public DbSet<AccountRoleRow> AccountRoles => Set<AccountRoleRow>();

    public DbSet<AchievementRow> Achievements => Set<AchievementRow>();

    public DbSet<AchievementTextRow> AchievementTexts => Set<AchievementTextRow>();

    public DbSet<UnlockedAchievementRow> UnlockedAchievements => Set<UnlockedAchievementRow>();

    public DbSet<WalletRow> Wallets => Set<WalletRow>();

    public DbSet<ProgressRow> Progress => Set<ProgressRow>();

    public DbSet<SkillAllocationRow> SkillAllocations => Set<SkillAllocationRow>();

    public DbSet<AccountPreferencesRow> AccountPreferences => Set<AccountPreferencesRow>();

    public DbSet<CosmeticRow> Cosmetics => Set<CosmeticRow>();

    public DbSet<CosmeticTextRow> CosmeticTexts => Set<CosmeticTextRow>();

    public DbSet<OwnedCosmeticRow> OwnedCosmetics => Set<OwnedCosmeticRow>();

    public DbSet<EquippedCosmeticRow> EquippedCosmetics => Set<EquippedCosmeticRow>();

    public DbSet<CosmeticClaimRow> CosmeticClaims => Set<CosmeticClaimRow>();

    public DbSet<CustomEventRow> CustomEvents => Set<CustomEventRow>();

    public DbSet<McpChangeRow> McpChanges => Set<McpChangeRow>();

    public DbSet<AchievementConditionRow> AchievementConditions => Set<AchievementConditionRow>();

    public DbSet<McpKeyRow> McpKeys => Set<McpKeyRow>();

    public DbSet<KeptLifeRow> KeptLives => Set<KeptLifeRow>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
        => configuration.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<AccountRow>(account =>
        {
            account.ToTable("accounts");
            account.HasKey(row => row.Id);
            account.Property(row => row.Username).HasMaxLength(MaxName).IsRequired();
            account.Property(row => row.UsernameKey).HasMaxLength(MaxName).IsRequired();
            account.Property(row => row.PhraseHash).HasMaxLength(256).IsRequired();
            account.Property(row => row.DisplayName).HasMaxLength(MaxName);
            account.HasIndex(row => new { row.UsernameKey, row.Tag }).IsUnique();
            account.HasMany(row => row.Devices).WithOne().HasForeignKey(device => device.AccountId).OnDelete(DeleteBehavior.Cascade);
            account.HasMany(row => row.Logins).WithOne().HasForeignKey(login => login.AccountId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<DeviceRow>(device =>
        {
            device.ToTable("devices");
            device.HasKey(row => row.Hash);
            device.Property(row => row.Hash).HasMaxLength(128);
            device.Property(row => row.Label).HasMaxLength(MaxName * 2);
            device.HasIndex(row => row.AccountId);
        });
        model.Entity<ExternalLoginRow>(login =>
        {
            login.ToTable("external_logins");
            login.HasKey(row => new { row.Provider, row.IdHash });
            login.Property(row => row.Provider).HasMaxLength(32);
            login.Property(row => row.IdHash).HasMaxLength(128);
            login.HasIndex(row => new { row.AccountId, row.Provider }).IsUnique();
        });
        model.Entity<ScoreRow>(score =>
        {
            score.ToTable("scores");
            score.HasKey(row => new { row.Period, row.Key });
            score.Property(row => row.Period).HasMaxLength(16);
            score.Property(row => row.Key).HasMaxLength(80);
            score.Property(row => row.Name).HasMaxLength(MaxName).IsRequired();
        });
        model.Entity<StatsHeadRow>(head =>
        {
            head.ToTable("stats_heads");
            head.HasKey(row => row.AccountId);
            head.Property(row => row.Version).IsConcurrencyToken();
        });
        model.Entity<StatValueRow>(value =>
        {
            value.ToTable("stat_values");
            value.HasKey(row => new { row.AccountId, row.Kind, row.Key });
            value.Property(row => row.Key).HasMaxLength(MaxName);
            value.Property(row => row.Kind).HasConversion<int>();
        });
        model.Entity<AppliedReportRow>(report =>
        {
            report.ToTable("applied_reports");
            report.HasKey(row => new { row.AccountId, row.ReportId });
            report.HasIndex(row => new { row.AccountId, row.Sequence });
        });
        model.Entity<AchievementRow>(achievement =>
        {
            achievement.ToTable("achievements");
            achievement.HasKey(row => row.Id);
            achievement.Property(row => row.Id).HasMaxLength(MaxName);
            achievement.Property(row => row.Icon).HasMaxLength(MaxName * 2).IsRequired();
            achievement.Property(row => row.Stat).HasMaxLength(MaxName).IsRequired();
            achievement.Property(row => row.Tier).HasMaxLength(16);
        });
        model.Entity<AchievementTextRow>(text =>
        {
            text.ToTable("achievement_texts");
            text.HasKey(row => new { row.AchievementId, row.Locale });
            text.Property(row => row.AchievementId).HasMaxLength(MaxName);
            text.Property(row => row.Locale).HasMaxLength(8);
            text.Property(row => row.Name).HasMaxLength(AchievementRules.MaxName * 2).IsRequired();
            text.Property(row => row.Description).HasMaxLength(AchievementRules.MaxDescription * 2).IsRequired();
            text.HasOne<AchievementRow>().WithMany().HasForeignKey(row => row.AchievementId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<AchievementConditionRow>(condition =>
        {
            condition.ToTable("achievement_conditions");
            condition.HasKey(row => row.AchievementId);
            condition.Property(row => row.AchievementId).HasMaxLength(MaxName);
            condition.Property(row => row.Scope).HasMaxLength(16).IsRequired();
            condition.Property(row => row.Also).HasMaxLength(1024).IsRequired();
            condition.HasOne<AchievementRow>().WithOne().HasForeignKey<AchievementConditionRow>(row => row.AchievementId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<UnlockedAchievementRow>(unlocked =>
        {
            unlocked.ToTable("unlocked_achievements");
            unlocked.HasKey(row => new { row.AccountId, row.AchievementId });
            unlocked.Property(row => row.AchievementId).HasMaxLength(MaxName);
            unlocked.HasOne<AchievementRow>().WithMany().HasForeignKey(row => row.AchievementId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<WalletRow>(wallet =>
        {
            wallet.ToTable("wallets");
            wallet.HasKey(row => row.AccountId);
            wallet.Property(row => row.LastDailyOn).HasMaxLength(10);
            wallet.Property(row => row.RuleCoinsOn).HasMaxLength(10);
            // rule_rewards counts the wallets rules paid on one day (docs/RULE_MECHANICS.md).
            wallet.HasIndex(row => row.RuleCoinsOn);
            wallet.Property(row => row.Version).IsConcurrencyToken();
        });
        model.Entity<ProgressRow>(progress =>
        {
            progress.ToTable("progress");
            progress.HasKey(row => row.AccountId);
            progress.Property(row => row.LastDailyOn).HasMaxLength(10);
            progress.Property(row => row.RuleXpOn).HasMaxLength(10);
            // rule_rewards counts the progress rules paid on one day (docs/RULE_MECHANICS.md).
            progress.HasIndex(row => row.RuleXpOn);
            progress.Property(row => row.Version).IsConcurrencyToken();
        });
        model.Entity<SkillAllocationRow>(skills =>
        {
            skills.ToTable("skill_allocations");
            skills.HasKey(row => row.AccountId);
            skills.Property(row => row.Ranks).HasMaxLength(Domain.Game.Rules.SkillRanks.MaxLength).IsRequired();
            skills.Property(row => row.Version).IsConcurrencyToken();
        });
        model.Entity<AccountPreferencesRow>(preferences =>
        {
            preferences.ToTable("account_preferences");
            preferences.HasKey(row => row.AccountId);
            preferences.Property(row => row.Document).HasMaxLength(1024).IsRequired();
            preferences.Property(row => row.Steering).HasMaxLength(16).IsRequired();
            preferences.Property(row => row.Version).IsConcurrencyToken();
        });
        model.Entity<KeptLifeRow>(kept =>
        {
            kept.ToTable("kept_lives");
            kept.HasKey(row => row.Id);
            kept.Property(row => row.OwnerKey).HasMaxLength(80).IsRequired();
            kept.Property(row => row.Origin).HasMaxLength(64).IsRequired();
            kept.Property(row => row.Kind).HasMaxLength(16).IsRequired();
            kept.Property(row => row.Document).HasMaxLength(8192).IsRequired();
            kept.Property(row => row.AbandonReport).HasMaxLength(8192);
            kept.Property(row => row.Version).IsConcurrencyToken();
            kept.HasIndex(row => new { row.OwnerKey, row.Outcome });
            kept.HasIndex(row => new { row.Outcome, row.ExpiresAt });
        });
        model.Entity<CosmeticRow>(cosmetic =>
        {
            cosmetic.ToTable("cosmetics");
            cosmetic.HasKey(row => row.Id);
            cosmetic.Property(row => row.Id).HasMaxLength(MaxName);
            cosmetic.Property(row => row.Kind).HasMaxLength(16).IsRequired();
            cosmetic.Property(row => row.Colors).HasMaxLength(128).IsRequired();
            cosmetic.Property(row => row.Style).HasMaxLength(16);
            cosmetic.Property(row => row.UnlockedBy).HasMaxLength(CosmeticRules.MaxUnlock);
        });
        model.Entity<CosmeticTextRow>(text =>
        {
            text.ToTable("cosmetic_texts");
            text.HasKey(row => new { row.CosmeticId, row.Locale });
            text.Property(row => row.CosmeticId).HasMaxLength(MaxName);
            text.Property(row => row.Locale).HasMaxLength(8);
            text.Property(row => row.Name).HasMaxLength(CosmeticRules.MaxName * 2).IsRequired();
            text.HasOne<CosmeticRow>().WithMany().HasForeignKey(row => row.CosmeticId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<CosmeticClaimRow>(claim =>
        {
            claim.ToTable("cosmetic_claims");
            claim.HasKey(row => row.CosmeticId);
            claim.Property(row => row.CosmeticId).HasMaxLength(MaxName);
            claim.HasOne<CosmeticRow>().WithMany().HasForeignKey(row => row.CosmeticId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<OwnedCosmeticRow>(owned =>
        {
            owned.ToTable("owned_cosmetics");
            owned.HasKey(row => new { row.AccountId, row.CosmeticId });
            owned.Property(row => row.CosmeticId).HasMaxLength(MaxName);
            owned.HasOne<CosmeticRow>().WithMany().HasForeignKey(row => row.CosmeticId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EquippedCosmeticRow>(equipped =>
        {
            equipped.ToTable("equipped_cosmetics");
            equipped.HasKey(row => new { row.AccountId, row.Kind });
            equipped.Property(row => row.Kind).HasMaxLength(16);
            equipped.Property(row => row.CosmeticId).HasMaxLength(MaxName);
            equipped.HasOne<CosmeticRow>().WithMany().HasForeignKey(row => row.CosmeticId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<RoleRow>(role =>
        {
            role.ToTable("roles");
            role.HasKey(row => row.Name);
            role.Property(row => row.Name).HasMaxLength(32);
            role.HasData(Application.Manager.Api.Accounts.Roles.All.Select(name => new RoleRow { Name = name }));
        });
        model.Entity<AccountRoleRow>(granted =>
        {
            granted.ToTable("account_roles");
            granted.HasKey(row => new { row.AccountId, row.Role });
            granted.Property(row => row.Role).HasMaxLength(32);
            granted.HasOne<AccountRow>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
            granted.HasOne<RoleRow>().WithMany().HasForeignKey(row => row.Role).OnDelete(DeleteBehavior.Restrict);
        });
        GameplayModel.Configure(model);
        GameplayPresetModel.Configure(model);
        CustomEventModel.Configure(model);
        McpChangeModel.Configure(model);
        McpKeyModel.Configure(model);
        UseSnakeCaseNames(model);
    }

    private static void UseSnakeCaseNames(ModelBuilder model)
    {
        foreach (var entity in model.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            foreach (var property in entity.GetProperties())
                property.SetColumnName(SnakeCase(property.Name));
            foreach (var key in entity.GetKeys())
                key.SetName($"pk_{table}");
            foreach (var index in entity.GetIndexes())
                index.SetDatabaseName($"{(index.IsUnique ? "ux" : "ix")}_{table}_{string.Join('_', index.Properties.Select(property => SnakeCase(property.Name)))}");
            foreach (var foreignKey in entity.GetForeignKeys())
                foreignKey.SetConstraintName($"fk_{table}_{foreignKey.PrincipalEntityType.GetTableName()}");
        }
    }

    internal static string SnakeCase(string name)
    {
        var text = new StringBuilder(name.Length + 4);
        for (var index = 0; index < name.Length; index++)
        {
            if (char.IsUpper(name[index]) && index > 0) text.Append('_');
            text.Append(char.ToLowerInvariant(name[index]));
        }
        return text.ToString();
    }
}

/// <summary>Stores a time as UTC and gives it back as UTC: the same instant, which is all the game ever asks of a time.</summary>
public sealed class UtcDateTimeOffsetConverter : ValueConverter<DateTimeOffset, DateTimeOffset>
{
    public UtcDateTimeOffsetConverter() : base(time => time.ToUniversalTime(), time => time.ToUniversalTime())
    {
    }
}
