using BeerHere.Domain.Users;

namespace BeerHere.Services;

public static class StatusText
{
    public static string Label(UserStatus status) => status switch
    {
        UserStatus.Thirsty => "🍺 Sugen!",
        UserStatus.Maybe => "🤔 Kanske senare",
        UserStatus.NotTonight => "😴 Inte ikväll",
        _ => "",
    };
}
