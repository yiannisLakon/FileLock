namespace FileLock.Core;

/// <summary>
/// The rules a password must satisfy when it is <b>set</b> — creating or changing the default,
/// or supplying one on the command line. Length only: modern guidance favours length over
/// forced complexity, and this app's audience is non-technical.
///
/// These rules are deliberately <b>not</b> applied when unlocking. An already-locked file must
/// always be openable regardless of its password, or a future tightening of the policy would
/// brick files locked under the older rules.
/// </summary>
public static class PasswordPolicy
{
    /// <summary>Shortest allowed password. There is no recovery and no backdoor, so this is the
    /// only guard against a trivially weak password.</summary>
    public const int MinLength = 8;

    /// <summary>Longest allowed password — a sanity cap only. The crypto handles any length
    /// (PBKDF2 hashes long inputs down), so this just rejects absurd/accidental input.</summary>
    public const int MaxLength = 1024;

    /// <summary>
    /// Returns a user-friendly error message if <paramref name="password"/> breaks policy, or
    /// <c>null</c> if it is acceptable. Length is measured in characters.
    /// </summary>
    public static string? Validate(string? password)
    {
        int length = password?.Length ?? 0;
        if (length < MinLength)
            return $"Use a password of at least {MinLength} characters.";
        if (length > MaxLength)
            return $"That password is too long — keep it under {MaxLength} characters.";
        return null;
    }

    /// <summary>Throws <see cref="InvalidPasswordException"/> if the password breaks policy.</summary>
    public static void Ensure(string? password)
    {
        string? error = Validate(password);
        if (error is not null)
            throw new InvalidPasswordException(error);
    }
}
