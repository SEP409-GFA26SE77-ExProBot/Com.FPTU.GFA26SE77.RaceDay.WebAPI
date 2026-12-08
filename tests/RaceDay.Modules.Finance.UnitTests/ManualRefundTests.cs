using RaceDay.Modules.Finance.Domain.Refunds;
using RaceDay.Modules.Finance.Domain.Ledger;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.UnitTests;

public sealed class ManualRefundTests
{
    private static RefundRequest NewRequest() => RefundRequest.Create(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 500_000, 500_000, 100,
        "Lỗi hệ thống khi thanh toán vé", isSystemErrorClaim: true);

    [Theory]
    [InlineData("", "001234", "NGUYEN VAN A")]
    [InlineData("VCB", "", "NGUYEN VAN A")]
    [InlineData("VCB", "123abc", "NGUYEN VAN A")]
    [InlineData("VCB", "123 456", "NGUYEN VAN A")]
    [InlineData("VCB", "001234", " ")]
    public void BankAccount_RejectsIncompleteOrInvalidDetails(string bank, string account, string holder)
        => Assert.Throws<DomainException>(() => NewRequest().SetBankAccount(bank, account, holder));

    [Fact]
    public void Approval_RequiresBank_AndFreezesSnapshot_WithoutCompletingRefund()
    {
        var refund = NewRequest();
        var manager = Guid.NewGuid();
        Assert.Throws<DomainException>(() => refund.Approve(manager));
        refund.SetBankAccount(" VCB ", "001234", " NGUYEN VAN A ", "970436");
        refund.Approve(manager);
        Assert.Equal(RefundRequestStatus.Approved, refund.Status);
        Assert.Equal("001234", refund.AccountNumber);
        Assert.Equal("970436", refund.Bin);
        Assert.Equal(manager, refund.ApprovedBy);
        Assert.Null(refund.TransferredAtUtc);
        Assert.Null(refund.ReceiptUrl);
        Assert.Throws<DomainException>(() => refund.SetBankAccount("ACB", "999", "B"));
        Assert.Throws<DomainException>(() => refund.Reject("Không hợp lệ"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///receipt.pdf")]
    [InlineData("khong-phai-url")]
    public void Confirmation_RequiresValidReceipt(string receipt)
    {
        var refund = NewRequest();
        refund.SetBankAccount("VCB", "001234", "A");
        refund.Approve(Guid.NewGuid());
        Assert.Throws<DomainException>(() => refund.ConfirmTransfer(Guid.NewGuid(), receipt));
        Assert.Equal(RefundRequestStatus.Approved, refund.Status);
    }

    [Fact]
    public void Confirmation_RequiresApproval_AndRecordsEvidenceOnce()
    {
        var refund = NewRequest();
        var manager = Guid.NewGuid();
        const string receipt = "https://example.com/receipt.pdf";
        Assert.Throws<DomainException>(() => refund.ConfirmTransfer(manager, receipt));
        refund.SetBankAccount("VCB", "001234", "A");
        refund.Approve(manager);
        refund.ConfirmTransfer(manager, receipt);
        Assert.Equal(RefundRequestStatus.Refunded, refund.Status);
        Assert.Equal(receipt, refund.ReceiptUrl);
        Assert.Equal(manager, refund.TransferredBy);
        Assert.NotNull(refund.TransferredAtUtc);
        Assert.Throws<DomainException>(() => refund.ConfirmTransfer(manager, receipt));
    }

    [Fact]
    public void Reservation_PreventsOrganizerWithdrawingRefund_ButDoesNotCountItAsPaid()
    {
        var ledger = EventLedger.Create(Guid.NewGuid(), Guid.NewGuid(), "Race", "VND");
        ledger.CreditTicketSale(1_000_000);
        ledger.ReserveRefund(300_000);
        Assert.Equal(650_000, ledger.EscrowHeld(5));
        Assert.Equal(0, ledger.RefundedTotal);
        ledger.CompleteRefund(300_000);
        Assert.Equal(650_000, ledger.EscrowHeld(5));
        Assert.Equal(0, ledger.RefundPending);
        Assert.Equal(300_000, ledger.RefundedTotal);
        Assert.Throws<DomainException>(() => ledger.CompleteRefund(300_000));
    }
}
