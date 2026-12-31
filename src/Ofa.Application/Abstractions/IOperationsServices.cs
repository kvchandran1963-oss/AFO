using Ofa.Application.DTOs;
using Ofa.Domain.Entities.Tenant;

namespace Ofa.Application.Abstractions;

public interface ISupermarketTokenService
{
    Task<ConsolidatedTokenViewDto> OpenOrGetTokenAsync(OpenTokenRequest request, CancellationToken ct = default);
    Task<ConsolidatedTokenViewDto> AddFloorItemsAsync(string tokenCode, AddTokenFloorItemsRequest request, CancellationToken ct = default);
    Task<ConsolidatedTokenViewDto> GetConsolidatedAsync(long branchId, string tokenCode, CancellationToken ct = default);
    Task<SalesInvoice> CheckoutMergeAllAsync(string tokenCode, TokenMergeCheckoutRequest request, long userId, CancellationToken ct = default);
    Task<IReadOnlyList<SalesInvoice>> CheckoutSplitAsync(string tokenCode, TokenSplitCheckoutRequest request, long userId, CancellationToken ct = default);
}

public interface IOperationsService
{
    Task<SalesInvoice> ConvertSalesOrderToSaleAsync(long salesOrderId, long documentTypeId, long financialYearId, string paymentMode, long userId, CancellationToken ct = default);
    Task<StockTransfer> CreateStockTransferAsync(CreateStockTransferRequest request, long userId, CancellationToken ct = default);
    Task<BillOfMaterial> CreateBomAsync(CreateBomRequest request, CancellationToken ct = default);
    Task<ProductionEntry> PostProductionEntryAsync(CreateProductionEntryRequest request, long userId, CancellationToken ct = default);
}
