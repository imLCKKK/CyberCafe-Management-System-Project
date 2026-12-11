using CyberManagement.Application.DTOs.Inventory;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CyberManagement.Infrastructure.Repositories
{
    public sealed class InventoryMovementRepository : IInventoryMovementRepository
    {
        private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
        private readonly ApplicationDbContext _context;

        public InventoryMovementRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        // Đọc tối đa 500 biến động mới nhất, chuyển thành DTO.
        public Task<IReadOnlyList<InventoryMovementDto>> GetRecentAsync(CancellationToken cancellationToken = default) =>
            GetRecentAsync(null, cancellationToken);

        public async Task<IReadOnlyList<InventoryMovementDto>> GetRecentAsync(
            InventoryMovementFilter? filter,
            CancellationToken cancellationToken = default)
        {
            var query = _context.InventoryTransactions.AsNoTracking().AsQueryable();

            if (filter is not null)
            {
                if (filter.ProductId.HasValue)
                    query = query.Where(x => x.ProductId == filter.ProductId.Value);

                if (!string.IsNullOrWhiteSpace(filter.Type))
                    query = query.Where(x => x.Type == filter.Type);

                if (filter.OrderId.HasValue)
                    query = query.Where(x => x.OrderId == filter.OrderId.Value);

                if (filter.OrderItemId.HasValue)
                    query = query.Where(x => x.OrderDetailId == filter.OrderItemId.Value);

                if (filter.From.HasValue)
                {
                    var fromUtc = new DateTimeOffset(
                        filter.From.Value.Year,
                        filter.From.Value.Month,
                        filter.From.Value.Day,
                        0, 0, 0, VietnamOffset).ToUniversalTime();
                    query = query.Where(x => x.CreatedAt >= fromUtc);
                }

                if (filter.To.HasValue)
                {
                    var toExclusiveUtc = new DateTimeOffset(
                        filter.To.Value.Year,
                        filter.To.Value.Month,
                        filter.To.Value.Day,
                        0, 0, 0, VietnamOffset).AddDays(1).ToUniversalTime();
                    query = query.Where(x => x.CreatedAt < toExclusiveUtc);
                }

                if (!string.IsNullOrWhiteSpace(filter.Query))
                {
                    var term = filter.Query.Trim();
                    var digits = term.TrimStart('#');
                    if (digits.StartsWith("SP", StringComparison.OrdinalIgnoreCase)
                        || digits.StartsWith("GM", StringComparison.OrdinalIgnoreCase)
                        || digits.StartsWith("DH", StringComparison.OrdinalIgnoreCase))
                    {
                        digits = digits[2..];
                    }
                    else if (digits.StartsWith("K", StringComparison.OrdinalIgnoreCase))
                    {
                        digits = digits[1..];
                    }

                    if (int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0)
                    {
                        query = query.Where(x =>
                            x.InvTransId == number
                            || x.ProductId == number
                            || x.OrderId == number
                            || x.OrderDetailId == number
                            || x.Reason.Contains(term)
                            || x.Product.ProductName.Contains(term)
                            || (x.Employee != null && x.Employee.FullName.Contains(term)));
                    }
                    else
                    {
                        query = query.Where(x =>
                            x.Reason.Contains(term)
                            || x.Product.ProductName.Contains(term)
                            || (x.Employee != null && x.Employee.FullName.Contains(term)));
                    }
                }
            }

            return await query
                .OrderByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.InvTransId)
                .Take(500)
                .Select(x => new InventoryMovementDto(
                    x.InvTransId,
                    x.ProductId,
                    x.Type,
                    x.Quantity,
                    x.After,
                    x.Reason,
                    x.OrderDetailId,
                    x.EmployeeId,
                    x.CreatedAt,
                    x.OrderId,
                    x.Before,
                    x.ReferenceType,
                    x.Product.ProductName,
                    x.Employee != null ? x.Employee.FullName : null))
                .ToListAsync(cancellationToken);
        }

        // Tìm biến động theo khóa thao tác để xử lý retry.
        public async Task<InventoryTransaction?> GetByOperationKeyAsync(string operationKey, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(operationKey) || operationKey.Length > 200)
            {
                throw new ArgumentException("Khóa thao tác phải có từ 1 đến 200 ký tự.", nameof(operationKey));
            }

            return await _context.InventoryTransactions
                .AsNoTracking()
                .Include(x => x.Product)
                .Include(x => x.Employee)
                .SingleOrDefaultAsync(
                    x => x.OperationKey == operationKey,
                    cancellationToken);
        }

        // Kiểm tra dòng món đã xuất hoặc hoàn tồn chưa.
        public async Task<InventoryTransaction?> GetByOrderDetailAsync(int orderDetailId, string type, CancellationToken cancellationToken = default)
        {
            if (orderDetailId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(orderDetailId));
            }

            if (type is not ("Sale" or "Return"))
            {
                throw new ArgumentException("Loại biến động theo dòng món phải là Sale hoặc Return.", nameof(type));
            }

            return await _context.InventoryTransactions
                .AsNoTracking()
                .Include(x => x.Product)
                .Include(x => x.Employee)
                .SingleOrDefaultAsync(
                    x => x.OrderDetailId == orderDetailId
                        && x.Type == type,
                    cancellationToken);
        }

        //	Đưa lịch sử mới vào DbContext để chờ lưu
        public async Task AddAsync(InventoryTransaction movement, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(movement);

            if (_context.Database.CurrentTransaction is null)
            {
                throw new InvalidOperationException("Phải mở transaction trước khi thêm lịch sử kho.");
            }

            await _context.InventoryTransactions.AddAsync(movement, cancellationToken);
        }
    }
}
