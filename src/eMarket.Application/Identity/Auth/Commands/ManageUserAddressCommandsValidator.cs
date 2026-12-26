using eMarket.Application.Identity.Addresses.Commands;
using FluentValidation;

namespace eMarket.Application.Identity.Addresses.Validators;

public sealed class UpdateUserAddressCommandValidator : AbstractValidator<UpdateUserAddressCommand>
{
    public UpdateUserAddressCommandValidator()
    {
        RuleFor(x => x.AddressId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(50);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.PhoneNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.AddressLine).NotEmpty().MaximumLength(500);
        RuleFor(x => x.City).NotEmpty().MaximumLength(100);
        RuleFor(x => x.District).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PostalCode).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Neighborhood).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Street).NotEmpty().MaximumLength(150);
        RuleFor(x => x.BuildingNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.ApartmentNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Latitude).InclusiveBetween(-90, 90);
        RuleFor(x => x.Longitude).InclusiveBetween(-180, 180);
    }
}

public sealed class SetDefaultUserAddressCommandValidator : AbstractValidator<SetDefaultUserAddressCommand>
{
    public SetDefaultUserAddressCommandValidator() => RuleFor(x => x.AddressId).NotEmpty();
}

public sealed class DeleteUserAddressCommandValidator : AbstractValidator<DeleteUserAddressCommand>
{
    public DeleteUserAddressCommandValidator() => RuleFor(x => x.AddressId).NotEmpty();
}
