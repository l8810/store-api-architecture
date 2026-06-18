using Microsoft.Extensions.Caching.Distributed;
using StoreApi.DTOs;
using StoreApi.Models;
using StoreApi.Repositories;
using System.Text.Json;

namespace StoreApi.Services
{
    public class GiftService : IGiftService
    {
        private readonly IGiftRepository _repository;
        private readonly IEmailService _emailService;
        private readonly ILogger<GiftService> _logger;
        private readonly IDistributedCache _cache;
        private readonly IConfiguration _configuration;

        private const string AllGiftsCacheKey = "gifts:all";
        private static string GiftByIdCacheKey(int id) => $"gift:{id}";

        public GiftService(
            IGiftRepository repository,
            IEmailService emailService,
            ILogger<GiftService> logger,
            IDistributedCache cache,
            IConfiguration configuration)
        {
            _repository = repository;
            _emailService = emailService;
            _logger = logger;
            _cache = cache;
            _configuration = configuration;
        }

        // ── READ ──────────────────────────────────────────────────────────────

        public async Task<List<GiftDtoWithCategoryAndDonor>> GetAllGiftsAsync()
        {
            var cached = await _cache.GetStringAsync(AllGiftsCacheKey);
            if (cached != null)
            {
                _logger.LogInformation("Cache HIT — {Key}", AllGiftsCacheKey);
                return JsonSerializer.Deserialize<List<GiftDtoWithCategoryAndDonor>>(cached)!;
            }

            var gifts = await _repository.GetAllGiftsAsync();
            var result = gifts.Select(MapToDetailedDto).ToList();

            var ttl = _configuration.GetValue<int>("CacheSettings:TtlSeconds");
            await _cache.SetStringAsync(
                AllGiftsCacheKey,
                JsonSerializer.Serialize(result),
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(ttl)
                });

            _logger.LogInformation("Cache MISS — {Key}. Fetched {Count} gifts from DB, cached for {Ttl}s",
                AllGiftsCacheKey, result.Count, ttl);
            return result;
        }

        public async Task<GiftDto?> GetGiftByIdAsync(int id)
        {
            var cacheKey = GiftByIdCacheKey(id);
            var cached = await _cache.GetStringAsync(cacheKey);
            if (cached != null)
            {
                _logger.LogInformation("Cache HIT — {Key}", cacheKey);
                return JsonSerializer.Deserialize<GiftDto>(cached);
            }

            var gift = await _repository.GetGiftByIdAsync(id);
            if (gift == null)
            {
                _logger.LogWarning("Gift with ID {GiftId} not found", id);
                return null;
            }

            var result = MapToDto(gift);
            var ttl = _configuration.GetValue<int>("CacheSettings:TtlSeconds");
            await _cache.SetStringAsync(
                cacheKey,
                JsonSerializer.Serialize(result),
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(ttl)
                });

            _logger.LogInformation("Cache MISS — {Key}. Fetched from DB, cached for {Ttl}s", cacheKey, ttl);
            return result;
        }

        // ── WRITE — with cache invalidation ───────────────────────────────────

        public async Task<GiftDtoWithCategoryAndDonor> CreateGiftAsync(CreateGiftDto dto)
        {
            var gift = new Gift
            {
                Name = dto.Name,
                Description = dto.Description,
                DonorId = dto.DonorId,
                Price = dto.Price,
                CategoryId = dto.CategoryId,
                Picture = dto.Picture
            };
            var created = await _repository.CreateGiftAsync(gift);
            var detailed = await _repository.GetGiftByIdAsync(created.Id);

            await _cache.RemoveAsync(AllGiftsCacheKey);
            _logger.LogInformation("Created gift ID {GiftId} — cache INVALIDATED: {Key}", created.Id, AllGiftsCacheKey);

            return MapToDetailedDto(detailed!);
        }

        public async Task<CreateGiftDto?> UpdateGiftAsync(int id, CreateGiftDto dto)
        {
            var gift = new Gift
            {
                Name = dto.Name,
                Description = dto.Description,
                DonorId = dto.DonorId,
                Price = dto.Price,
                CategoryId = dto.CategoryId,
                Picture = dto.Picture
            };
            var updated = await _repository.UpdateGiftAsync(id, gift);
            if (updated == null)
            {
                _logger.LogWarning("Update failed — gift with ID {GiftId} not found", id);
                return null;
            }

            await _cache.RemoveAsync(AllGiftsCacheKey);
            await _cache.RemoveAsync(GiftByIdCacheKey(id));
            _logger.LogInformation("Updated gift ID {GiftId} — cache INVALIDATED: {Key1}, {Key2}",
                id, AllGiftsCacheKey, GiftByIdCacheKey(id));

            return new CreateGiftDto
            {
                Name = updated.Name,
                Description = updated.Description,
                DonorId = updated.DonorId,
                Price = updated.Price,
                CategoryId = updated.CategoryId,
                Picture = updated.Picture,
                WinnerId = updated.WinnerId,
                WinnerName = updated.Winner?.Name
            };
        }

        public async Task<bool> DeleteGiftAsync(int id)
        {
            var result = await _repository.DeleteGiftAsync(id);
            if (result)
            {
                await _cache.RemoveAsync(AllGiftsCacheKey);
                await _cache.RemoveAsync(GiftByIdCacheKey(id));
                _logger.LogInformation("Deleted gift ID {GiftId} — cache INVALIDATED: {Key1}, {Key2}",
                    id, AllGiftsCacheKey, GiftByIdCacheKey(id));
            }
            else
            {
                _logger.LogWarning("Delete failed — gift with ID {GiftId} not found", id);
            }
            return result;
        }

        // ── LOTTERY — invalidates because WinnerId changes ────────────────────

        public async Task<UserWinerDTO?> LotteryForGiftAsync(int id)
        {
            _logger.LogInformation("Starting lottery for gift ID {GiftId}", id);
            var win = await _repository.LotteryForGiftAsync(id);

            if (win == null)
            {
                _logger.LogWarning("Lottery for gift ID {GiftId} had no participants", id);
                return null;
            }

            _logger.LogInformation("Lottery winner for gift ID {GiftId}: user ID {UserId} ({UserEmail})",
                id, win.Id, win.Email);
            await _emailService.SendWinnerNotificationAsync(id);

            await _cache.RemoveAsync(AllGiftsCacheKey);
            await _cache.RemoveAsync(GiftByIdCacheKey(id));
            _logger.LogInformation("Lottery draw done — cache INVALIDATED: {Key1}, {Key2}",
                AllGiftsCacheKey, GiftByIdCacheKey(id));

            return new UserWinerDTO { Id = win.Id, Name = win.Name, Email = win.Email };
        }

        // ── Filtering / search — no caching (dynamic queries) ─────────────────

        public async Task<List<GiftDto>> GetGiftsByDonorNameAsync(string name) =>
            (await _repository.GetGiftsByDonorNameAsync(name)).Select(MapToDto).ToList();

        public async Task<List<GiftDto>> GetGiftsByCategoryIdAsync(int id) =>
            (await _repository.GetGiftsByCategoryIdAsync(id)).Select(MapToDto).ToList();

        public async Task<List<GiftDto>> SearchGiftsByNameAsync(string name) =>
            (await _repository.SearchGiftsByNameAsync(name)).Select(MapToDto).ToList();

        public async Task<DonorDto?> GetDonorByGiftIdAsync(int id)
        {
            var d = await _repository.GetDonorByGiftIdAsync(id);
            return d == null ? null : new DonorDto { Id = d.Id, Name = d.Name, Email = d.Email, Phone = d.Phone, Address = d.Address };
        }

        public async Task<List<GiftDto>> GetGiftsByPurchaseCountAsync(int count) =>
            (await _repository.GetGiftsByPurchaseCountAsync(count)).Select(MapToDto).ToList();

        // ── Mappers ───────────────────────────────────────────────────────────

        private GiftDto MapToDto(Gift g) => new GiftDto
        {
            Id = g.Id,
            Name = g.Name,
            Description = g.Description,
            DonorId = g.DonorId,
            Price = g.Price,
            CategoryId = g.CategoryId,
            Picture = g.Picture,
            WinnerId = g.WinnerId,
            WinnerName = g.Winner?.Name
        };

        private GiftDtoWithCategoryAndDonor MapToDetailedDto(Gift g) => new GiftDtoWithCategoryAndDonor
        {
            Id = g.Id,
            Name = g.Name,
            Description = g.Description,
            DonorId = g.DonorId,
            DonorName = g.Donor?.Name,
            Price = g.Price,
            CategoryId = g.CategoryId,
            CategoryName = g.Category?.Name,
            Picture = g.Picture,
            WinnerId = g.WinnerId,
            WinnerName = g.Winner?.Name,
        };
    }
}
