using Stowage.Core.Passwords;

namespace Stowage.Core.Tests.Passwords;

public class PasswordRulesTests
{
    [Fact]
    public void WordListIsComplete()
    {
        string[] words = PasswordRules.LoadWords();

        Assert.Equal(2048, words.Length);
        Assert.Equal(2048, words.Select(word => word[..Math.Min(4, word.Length)]).Distinct().Count());
        Assert.All(words, word => Assert.Matches("^[a-z]{3,8}$", word));
    }

    [Fact]
    public void GeneratedPasswordsAreRandomAndAcceptable()
    {
        string[] passwords = [.. Enumerable.Range(0, 1000).Select(_ => PasswordRules.Generate())];

        Assert.Equal(1000, passwords.Distinct().Count());
        Assert.All(passwords, password => Assert.True(PasswordRules.IsLongEnough(password)));
        Assert.All(passwords, password => Assert.Equal(PasswordRules.GeneratedWordCount, password.Split('-').Length));

        // 7000 draws from 2048 words leave out about 67 of them. Far fewer used words would mean a broken generator.
        Assert.InRange(passwords.SelectMany(password => password.Split('-')).Distinct().Count(), 1900, 2048);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("12345678901", false)]
    [InlineData("123456789012", true)]
    public void ShortPasswordsAreRefused(string password, bool expected) =>
        Assert.Equal(expected, PasswordRules.IsLongEnough(password));
}
