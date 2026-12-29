using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Sales.Payments.Services;

namespace eMarket.UnitTests.Payments;

public class CheckoutVerificationTests
{
    [Theory]
    [InlineData("10.00","10.0","TRY",1,true)]
    [InlineData("10.00","10.0","TRY",0,false)]
    [InlineData("10.00","10.0","TRY",null,false)]
    [InlineData("10.00","10.0","USD",1,false)]
    [InlineData("10.001","10.0","TRY",1,false)]
    [InlineData("10.00","1,0","TRY",1,false)]
    [InlineData("10.00","9.99","TRY",1,false)]
    public void ConfirmationRequiresExactAmountsCurrencyAndApproval(string price,string paid,string currency,int? fraud,bool accepted)
    {
        var checkout = new PaymentCheckoutResult(true,"provider",null,null,"basket",price,paid,currency)
        { VerificationStatus = PaymentVerificationStatus.Succeeded, FraudStatus = fraud };
        Assert.Equal(accepted,OrderPaymentConfirmationService.ValidateSettlement(checkout,10m,"TRY").IsSuccess);
        Assert.True(OrderPaymentConfirmationService.ValidateSettlement(
            checkout with { VerificationStatus = PaymentVerificationStatus.Pending },10m,"TRY").IsFailure);
        Assert.True(OrderPaymentConfirmationService.ValidateSettlement(
            checkout with { IsSuccess = false },10m,"TRY").IsFailure);
    }
}
