using BlueMoonApartementManagementConsole.BackEnd.Models.DTOs;
using BlueMoonApartementManagementConsole.BackEnd.Models.Enities;
using BlueMoonApartementManagementConsole.BackEnd.Repositories;
using BlueMoonApartementManagementConsole.BackEnd.Services;
using Microsoft.Extensions.Time.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>Quy tắc tạo tòa nhà: chuẩn hóa tên, chặn trùng (không phân biệt hoa thường), ghi nhật ký.</summary>
public class BuildingServiceTests
{
    private readonly FakeBuildingRepository _buildings = new();
    private readonly FakeAuditService _audit = new();
    private readonly FakeTimeProvider _clock =
        new(new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.Zero));

    private BuildingService Service => new(_buildings, _audit, _clock);

    [Fact]
    public async Task Create_TrimsName_SavesAndAudits()
    {
        var result = await Service.CreateAsync(7, "admin", new CreateBuildingRequest { Name = "  Tòa A  " });

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal("Tòa A", result.Data!.Name);
        var saved = Assert.Single(_buildings.Items);
        Assert.Equal("Tòa A", saved.Name);
        Assert.Equal(_clock.GetUtcNow(), saved.CreatedAt);
        var log = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction.CreateBuilding, log.Action);
        Assert.Equal(7, log.UserId);
        Assert.Equal(saved.Id, int.Parse(log.Target!));
    }

    [Fact]
    public async Task Create_DuplicateName_IsRejected_CaseInsensitive()
    {
        _buildings.Items.Add(new BuildingEntity { Id = 1, Name = "Tòa A" });

        var result = await Service.CreateAsync(7, "admin", new CreateBuildingRequest { Name = "  tòa a " });

        Assert.Equal(ProfileStatus.Conflict, result.Status);
        Assert.Single(_buildings.Items);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Create_EmptyName_IsRejected()
    {
        var result = await Service.CreateAsync(7, "admin", new CreateBuildingRequest { Name = "   " });

        Assert.Equal(ProfileStatus.Invalid, result.Status);
        Assert.Empty(_buildings.Items);
        Assert.Empty(_audit.Entries);
    }

    private sealed class FakeBuildingRepository : IBuildingRepository
    {
        private int _nextId = 1;
        public List<BuildingEntity> Items { get; } = [];

        public Task<IReadOnlyList<BuildingEntity>> GetAllAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<BuildingEntity>>(
                Items.OrderBy(b => b.Name, StringComparer.Ordinal).ToList());

        public Task<bool> NameExistsAsync(string name, CancellationToken ct = default) =>
            Task.FromResult(Items.Any(b =>
                string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)));

        public Task AddAsync(BuildingEntity entity, CancellationToken ct = default)
        {
            entity.Id = _nextId++;
            Items.Add(entity);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeAuditService : IAuditService
    {
        public List<(AuditAction Action, string Username, int? UserId, string? Target, string? Detail)>
            Entries { get; } = [];

        public Task LogAsync(AuditAction action, string username, int? userId = null,
            string? target = null, string? detail = null, CancellationToken ct = default)
        {
            Entries.Add((action, username, userId, target, detail));
            return Task.CompletedTask;
        }

        public Task<PagedResult<AuditLogDto>> QueryAsync(AuditQuery query, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
