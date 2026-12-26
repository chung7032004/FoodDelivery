using FoodDelivery.Common;
using FoodDelivery.DTOs.Finance;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces.IFinance;

namespace FoodDelivery.Service.Implements.Finance;

/// <summary>
/// Kiểm soát hạn mức ký quỹ &amp; khóa nhận đơn COD khi Ví Shipper vượt quá ngưỡng nợ cho phép.
/// Shipper đang bị khóa COD vẫn được phép nhận đơn thanh toán Online (VNPay / Ví) để tự cày thu nhập bù nợ.
/// </summary>
public sealed class ShipperCodPolicyService : IShipperCodPolicyService
{
    private readonly IWalletRepository _walletRepository;
    private readonly IPlatformWalletRepository _platformWalletRepository;
    private readonly IOrderSettlementCalculator _settlementCalculator;

    public ShipperCodPolicyService(
        IWalletRepository walletRepository,
        IPlatformWalletRepository platformWalletRepository,
        IOrderSettlementCalculator settlementCalculator)
    {
        _walletRepository = walletRepository;
        _platformWalletRepository = platformWalletRepository;
        _settlementCalculator = settlementCalculator;
    }

    public decimal EstimateCodDeduction(Order order, PlatformWallet settings)
    {
        var calc = _settlementCalculator.Calculate(order, settings);
        return Math.Max(0m, order.TotalAmount - calc.ShipperNetPayout);
    }

    public async Task<Result> ValidateCanAcceptOrderAsync(
        Guid shipperUserId,
        Order order,
        OrderDetail orderDetail,
        CancellationToken cancellationToken = default)
    {
        // Đơn thanh toán Online không phát sinh nợ thu hộ COD -> luôn cho phép nhận để shipper tăng số dư ví
        if (orderDetail.PaymentMethod != PaymentMethod.Cash)
            return Result.Success();

        var treasury = await _platformWalletRepository.GetOrCreateTreasuryAsync(cancellationToken);
        var creditLimit = Math.Max(0m, treasury.ShipperCodCreditLimit);
        var currentBalance = await _walletRepository.GetBalanceAsync(shipperUserId, cancellationToken);
        var expectedCodDeduction = EstimateCodDeduction(order, treasury);
        var projectedBalance = currentBalance - expectedCodDeduction;

        if (projectedBalance < -creditLimit)
        {
            var requiredTopUp = Math.Ceiling((-creditLimit) - projectedBalance);
            return HttpErrors.Conflict(
                "SHIPPER_COD_LIMIT_EXCEEDED",
                $"Ví của bạn ({currentBalance:N0}đ) không đủ hạn mức nhận đơn COD này (cần khấu trừ dự kiến {expectedCodDeduction:N0}đ, hạn mức nợ tối đa {creditLimit:N0}đ). Vui lòng nộp/nạp thêm tối thiểu {requiredTopUp:N0}đ hoặc nhận đơn thanh toán Online để bù số dư.");
        }

        return Result.Success();
    }

    public async Task<Result<ShipperCodWalletStatusDto>> GetCodStatusAsync(
        Guid shipperUserId,
        CancellationToken cancellationToken = default)
    {
        var treasury = await _platformWalletRepository.GetOrCreateTreasuryAsync(cancellationToken);
        var creditLimit = Math.Max(0m, treasury.ShipperCodCreditLimit);
        var balance = await _walletRepository.GetBalanceAsync(shipperUserId, cancellationToken);
        var currentDebt = balance < 0m ? -balance : 0m;
        var availableCapacity = Math.Max(0m, balance + creditLimit);
        var isLocked = availableCapacity <= 0m;

        var statusMessage = isLocked
            ? $"Đã khóa nhận đơn COD do công nợ ({currentDebt:N0}đ) chạm hạn mức {creditLimit:N0}đ. Bạn vẫn có thể chạy đơn thanh toán Online hoặc nộp bù tiền mặt/chuyển khoản cho Admin."
            : currentDebt > 0m
                ? $"Đang có công nợ COD {currentDebt:N0}đ. Hạn mức nhận thêm COD còn lại: {availableCapacity:N0}đ."
                : $"Đủ điều kiện nhận đơn COD (hạn mức khả dụng: {availableCapacity:N0}đ).";

        return Result<ShipperCodWalletStatusDto>.Success(new ShipperCodWalletStatusDto(
            WalletBalance: balance,
            CodCreditLimit: creditLimit,
            CurrentCodDebt: currentDebt,
            AvailableCodCapacity: availableCapacity,
            IsCodLocked: isLocked,
            StatusMessage: statusMessage));
    }
}
