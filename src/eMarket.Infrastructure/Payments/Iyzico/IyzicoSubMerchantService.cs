using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.ValueObjects;
using Iyzipay;
using Iyzipay.Model;
using Iyzipay.Request;
using Microsoft.Extensions.Options;

namespace eMarket.Infrastructure.Payments.Iyzico;

internal sealed class IyzicoSubMerchantService
    : IIyzicoSubMerchantService
{
    private readonly IBusinessRepository _businessRepository;
    private readonly IyzicoOptions _options;
    private readonly ISensitiveDataProtector _sensitiveDataProtector;
    public IyzicoSubMerchantService(
        IBusinessRepository businessRepository,
        IOptions<IyzicoOptions> options,
        ISensitiveDataProtector sensitiveDataProtector)
    {
        _businessRepository = businessRepository;
        _options = options.Value;
        _sensitiveDataProtector = sensitiveDataProtector;
    }

    public async Task<SubMerchantProvisioningResult> RetrieveAsync(Guid businessId, CancellationToken cancellationToken)
    {
        var externalId = businessId.ToString();
        var result = await SubMerchant.Retrieve(new RetrieveSubMerchantRequest
        {
            Locale = Locale.TR.ToString(),
            ConversationId = externalId,
            SubMerchantExternalId = externalId
        }, new Iyzipay.Options
        {
            ApiKey = _options.ApiKey,
            SecretKey = _options.SecretKey,
            BaseUrl = _options.BaseUrl
        }).WaitAsync(cancellationToken);
        if (!string.Equals(result.Status, "success", StringComparison.OrdinalIgnoreCase) ||
            result.SubMerchantExternalId != externalId || string.IsNullOrWhiteSpace(result.SubMerchantKey))
            return new(false, null, null, "Provider reconciliation required.");
        return new(true, result.SubMerchantKey, result.Status, null);
    }

    public async Task<SubMerchantProvisioningResult> CreateAsync(
        Guid businessId,
        CancellationToken cancellationToken = default)
    {
        var business = await _businessRepository.GetByIdAsync(
            BusinessId.Create(businessId),
            cancellationToken);

        if (business is null)
        {
            return new SubMerchantProvisioningResult(
                false,
                null,
                null,
                "Business was not found.");
        }

        if (!string.IsNullOrWhiteSpace(
                business.IyzicoSubMerchantKey))
        {
            return new SubMerchantProvisioningResult(
                true,
                business.IyzicoSubMerchantKey,
                business.IyzicoSubMerchantStatus,
                null);
        }

        var merchant = business.MerchantDetails;

        if (!TryNormalizeTurkishPhone(merchant.PhoneNumber, out var gsmNumber))
        {
            return new SubMerchantProvisioningResult(
                false,
                null,
                null,
                "Merchant phone number must be a valid Turkish mobile number.");
        }

        var options = new Iyzipay.Options
        {
            ApiKey = _options.ApiKey,
            SecretKey = _options.SecretKey,
            BaseUrl = _options.BaseUrl
        };
        var request = new CreateSubMerchantRequest
        {
            Locale = Locale.TR.ToString(),
            ConversationId = business.Id.Value.ToString(),

            SubMerchantExternalId =
                business.Id.Value.ToString(),

            SubMerchantType =
                MapMerchantType(merchant.MerchantType),

            Address = merchant.Address,
            ContactName = GetContactName(merchant.LegalName),
            ContactSurname = GetContactSurname(merchant.LegalName),
            Email = merchant.Email,
            GsmNumber = gsmNumber,
            Name = merchant.LegalName,
            Iban = merchant.Iban,

            Currency = Currency.TRY.ToString()
        };

        if (merchant.MerchantType == MerchantType.Personal)
        {
            if (string.IsNullOrWhiteSpace(merchant.IdentityNumber))
                return new(false, null, null, "Merchant identity is required.");
            request.IdentityNumber =
                _sensitiveDataProtector.Unprotect(
                    merchant.IdentityNumber);
        }
        else
        {
            request.TaxNumber =
                merchant.TaxNumber;

            request.TaxOffice =
                merchant.TaxOffice;

            request.LegalCompanyTitle =
                merchant.LegalName;
        }

        try
        {

            var response =
                await SubMerchant.Create(
                    request,
                    options);


            if (!string.Equals(
                response.Status,
                Status.SUCCESS.ToString(),
                StringComparison.OrdinalIgnoreCase))
            {
                return new SubMerchantProvisioningResult(
                    false,
                    null,
                    response.Status,
                    $"iyzico sub-merchant creation failed: {response.ErrorCode} - {response.ErrorMessage}");
            }

            if (string.IsNullOrWhiteSpace(response.SubMerchantKey))
            {
                return new SubMerchantProvisioningResult(
                    false,
                    null,
                    response.Status,
                    "iyzico returned SUCCESS without a SubMerchantKey.");
            }

            return new SubMerchantProvisioningResult(
                true,
                response.SubMerchantKey,
                response.Status,
                null);

        }
        catch (Exception ex)
        {
            return new SubMerchantProvisioningResult(
                false,
                null,
                null,
                ex.Message);
        }
    }

    private static bool TryNormalizeTurkishPhone(
        string? phone,
        out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(phone))
            return false;

        var digits = new string(phone.Where(char.IsDigit).ToArray());

        if (digits.StartsWith("0090", StringComparison.Ordinal))
            digits = digits[4..];
        else if (digits.StartsWith("90", StringComparison.Ordinal))
            digits = digits[2..];
        else if (digits.StartsWith("0", StringComparison.Ordinal))
            digits = digits[1..];

        if (digits.Length != 10 || digits[0] != '5')
            return false;

        normalized = $"+90{digits}";
        return true;
    }

    private static string MapMerchantType(
        MerchantType merchantType)
    {
        if (merchantType == MerchantType.Personal)
        {
            return "PERSONAL";
        }

        if (merchantType == MerchantType.PrivateCompany)
        {
            return "PRIVATE_COMPANY";
        }

        if (merchantType ==
            MerchantType.LimitedOrJointStockCompany)
        {
            return "LIMITED_OR_JOINT_STOCK_COMPANY";
        }

        throw new InvalidOperationException(
            $"Unsupported merchant type: {merchantType.Name}");
    }

    private static string GetContactName(
        string legalName)
    {
        var parts = legalName
            .Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries);

        return parts.Length > 1
            ? string.Join(
                ' ',
                parts.Take(parts.Length - 1))
            : legalName;
    }

    private static string GetContactSurname(
        string legalName)
    {
        var parts = legalName
            .Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries);

        return parts.Length > 1
            ? parts[^1]
            : legalName;
    }

    public async Task<SubMerchantProvisioningResult> UpdatePersonalSubMerchantAsync(
        Guid businessId,
        CancellationToken cancellationToken = default)
    {
        var business = await _businessRepository.GetByIdAsync(
            BusinessId.Create(businessId),
            cancellationToken);

        if (business is null)
        {
            return new SubMerchantProvisioningResult(
                false, null, null, "Business was not found.");
        }

        var merchant = business.MerchantDetails;

        if (!TryNormalizeTurkishPhone(merchant.PhoneNumber, out var gsmNumber))
        {
            return new SubMerchantProvisioningResult(
                false, null, null,
                "Merchant phone number must be a valid Turkish mobile number.");
        }

        if (merchant.MerchantType != MerchantType.Personal)
        {
            return new SubMerchantProvisioningResult(
                false, null, null,
                "This method is only for personal sub-merchants.");
        }

        if (string.IsNullOrWhiteSpace(business.IyzicoSubMerchantKey))
        {
            return new SubMerchantProvisioningResult(
                false, null, null,
                "SubMerchantKey is missing.");
        }

        if (string.IsNullOrWhiteSpace(merchant.IdentityNumber))
        {
            return new SubMerchantProvisioningResult(
                false, null, null,
                "IdentityNumber is missing in the database.");
        }

        var options = new Iyzipay.Options
        {
            ApiKey = _options.ApiKey,
            SecretKey = _options.SecretKey,
            BaseUrl = _options.BaseUrl
        };

        var request = new UpdateSubMerchantRequest
        {
            Locale = Locale.TR.ToString(),
            ConversationId = business.Id.Value.ToString(),
            SubMerchantKey = business.IyzicoSubMerchantKey,
            Address = merchant.Address,
            ContactName = GetContactName(merchant.LegalName),
            ContactSurname = GetContactSurname(merchant.LegalName),
            Email = merchant.Email,
            GsmNumber = gsmNumber,
            Name = merchant.LegalName,
            Iban = merchant.Iban,
            IdentityNumber =
    _sensitiveDataProtector.Unprotect(
        merchant.IdentityNumber),
            Currency = Currency.TRY.ToString()
        };

        var response = await SubMerchant.Update(request, options);

        if (!string.Equals(
            response.Status,
            Status.SUCCESS.ToString(),
            StringComparison.OrdinalIgnoreCase))
        {
            return new SubMerchantProvisioningResult(
                false,
                null,
                response.Status,
                $"{response.ErrorCode}: {response.ErrorMessage}");
        }

        return new SubMerchantProvisioningResult(
            true,
            response.SubMerchantKey,
            response.Status,
            null);
    }

}

