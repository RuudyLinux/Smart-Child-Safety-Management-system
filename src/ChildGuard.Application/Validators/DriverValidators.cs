using ChildGuard.Application.DTOs;
using FluentValidation;

namespace ChildGuard.Application.Validators;

public class DriverActivateRequestValidator : AbstractValidator<DriverActivateRequest>
{
    public DriverActivateRequestValidator()
    {
        RuleFor(x => x.EmployeeCode).NotEmpty().MaximumLength(30);
        RuleFor(x => x.ActivationCode).NotEmpty().MaximumLength(20);
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(8).MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Password must contain an uppercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain a digit.");
        RuleFor(x => x.DeviceLabel).MaximumLength(100);
    }
}

public class DriverLoginRequestValidator : AbstractValidator<DriverLoginRequest>
{
    public DriverLoginRequestValidator()
    {
        RuleFor(x => x.EmployeeCode).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
        RuleFor(x => x.DeviceSecret).NotEmpty().MaximumLength(100);
    }
}

public class StartTripRequestValidator : AbstractValidator<StartTripRequest>
{
    public StartTripRequestValidator()
    {
        RuleFor(x => x.Direction).IsInEnum();
        RuleFor(x => x.BusId).GreaterThan(0).When(x => x.BusId is not null);
    }
}

public class TripScanRequestValidator : AbstractValidator<TripScanRequest>
{
    public TripScanRequestValidator()
    {
        RuleFor(x => x.CardUid).NotEmpty().MaximumLength(64)
            .Matches("^[A-Za-z0-9:\\-]+$").WithMessage("Card UID may contain letters, digits, ':' and '-' only.");
        RuleFor(x => x.StopId).GreaterThan(0);
        RuleFor(x => x.ScanId).NotEmpty().MaximumLength(64)
            .Matches("^[A-Za-z0-9:_\\-\\.]+$").WithMessage("Scan id may contain letters, digits and : _ - . only.");
    }
}

public class ResolveDiscrepancyRequestValidator : AbstractValidator<ResolveDiscrepancyRequest>
{
    public ResolveDiscrepancyRequestValidator()
    {
        RuleFor(x => x.Resolution).NotEmpty().MaximumLength(500);
    }
}
