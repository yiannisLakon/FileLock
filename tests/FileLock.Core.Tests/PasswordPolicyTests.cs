using FileLock.Core;
using Xunit;

namespace FileLock.Core.Tests;

/// <summary>
/// Unit tests for the password length policy. The policy is enforced only when a password is
/// <em>set</em>; the "unlock is never blocked" invariant is covered in <see cref="FileCryptorTests"/>.
/// </summary>
public sealed class PasswordPolicyTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("1234567")] // 7 chars — one below the minimum
    public void Validate_RejectsTooShort(string? password)
    {
        Assert.NotNull(PasswordPolicy.Validate(password));
    }

    [Theory]
    [InlineData("12345678")] // exactly the minimum
    [InlineData("correct horse battery staple")]
    public void Validate_AcceptsAtOrAboveMinimum(string password)
    {
        Assert.Null(PasswordPolicy.Validate(password));
    }

    [Fact]
    public void Validate_AcceptsExactlyMaxLength()
    {
        Assert.Null(PasswordPolicy.Validate(new string('x', PasswordPolicy.MaxLength)));
    }

    [Fact]
    public void Validate_RejectsOverMaxLength()
    {
        Assert.NotNull(PasswordPolicy.Validate(new string('x', PasswordPolicy.MaxLength + 1)));
    }

    [Fact]
    public void Ensure_ThrowsOnInvalid()
    {
        Assert.Throws<InvalidPasswordException>(() => PasswordPolicy.Ensure("short"));
    }

    [Fact]
    public void Ensure_DoesNotThrowOnValid()
    {
        PasswordPolicy.Ensure(new string('x', PasswordPolicy.MinLength)); // must not throw
    }
}
