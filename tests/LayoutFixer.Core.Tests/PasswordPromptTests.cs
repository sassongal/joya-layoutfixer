namespace LayoutFixer.Core.Tests;

public class PasswordPromptTests
{
    [Theory]
    [InlineData("password: ")]
    [InlineData("[sudo] password for gal: ")]
    [InlineData("Enter passphrase for key '/home/gal/.ssh/id_ed25519':")]
    [InlineData("Password: ****")]
    [InlineData("הקלידו סיסמה:")]
    public void A_password_prompt(string line) => Assert.True(PasswordPrompt.Matches(line));

    [Theory]
    [InlineData("$ akuo")]
    [InlineData("the password was changed")]
    [InlineData("name:")]
    [InlineData("")]
    public void Anything_else(string line) => Assert.False(PasswordPrompt.Matches(line));
}
