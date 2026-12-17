using PlanMi.Application.Appointments;
using PlanMi.Application.Common;
using PlanMi.Domain.Enums;
using S = PlanMi.Domain.Enums.AppointmentStatus;

namespace PlanMi.UnitTests;

public class AppointmentRulesTests
{
    [Theory]
    [InlineData(S.Pending, S.Confirmed, true)]
    [InlineData(S.Pending, S.Cancelled, true)]
    [InlineData(S.Pending, S.Completed, false)]
    [InlineData(S.Confirmed, S.Cancelled, true)]
    [InlineData(S.Confirmed, S.Completed, true)]
    [InlineData(S.Confirmed, S.NoShow, true)]
    [InlineData(S.Confirmed, S.Pending, false)]
    [InlineData(S.Completed, S.NoShow, true)]
    [InlineData(S.NoShow, S.Completed, true)]
    [InlineData(S.Completed, S.Cancelled, false)]
    [InlineData(S.Cancelled, S.Confirmed, false)]
    [InlineData(S.Cancelled, S.Pending, false)]
    public void Status_transitions(AppointmentStatus from, AppointmentStatus to, bool allowed) =>
        Assert.Equal(allowed, AppointmentService.IsAllowedTransition(from, to));

    [Fact]
    public void Cancelled_is_terminal() =>
        Assert.All(Enum.GetValues<S>(), to => Assert.False(AppointmentService.IsAllowedTransition(S.Cancelled, to)));

    [Theory]
    [InlineData("0532 000 00 00")]
    [InlineData("+90 (532) 000-0000")]
    [InlineData("05320000000")]
    public void Valid_phones(string phone) => Assert.Equal(phone, Validate.Phone(phone));

    [Theory]
    [InlineData("abc")]
    [InlineData("123")]
    [InlineData("+90 532 000 00 00 00 00 00")]
    [InlineData("0532-000-0000; DROP")]
    public void Invalid_phones(string phone) =>
        Assert.Equal("validation.phone", Assert.Throws<ValidationAppException>(() => Validate.Phone(phone)).ErrorCode);
}
