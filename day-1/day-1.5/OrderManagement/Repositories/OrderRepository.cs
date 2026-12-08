using Microsoft.EntityFrameworkCore;
using OrderManagement.Data;
using OrderManagement.Models;

namespace OrderManagement.Repositories;

public sealed class OrderRepository(OrdersDbContext db) : IOrderRepository
{
    public async Task<Order> AddAsync(Order order, CancellationToken cancellationToken)
    {
        db.Orders.Add(order);
        await db.SaveChangesAsync(cancellationToken);
        return order;
    }

    public Task<Order?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        db.Orders.AsNoTracking().Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
}
