namespace BeerHere.Domain.Users;

/// <summary>A friendly "how are you feeling" signal shown to friends for a few hours.</summary>
public enum UserStatus
{
    None = 0,
    Thirsty = 1,      // "Sugen!"
    Maybe = 2,        // "Kanske senare"
    NotTonight = 3,   // "Inte ikväll"
}
