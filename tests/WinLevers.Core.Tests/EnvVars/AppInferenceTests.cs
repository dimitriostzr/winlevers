using Xunit;
using WinLevers.Core.EnvVars.Analysis;

namespace WinLevers.Core.Tests.EnvVars;

public class AppInferenceTests
{
    [Theory]
    [InlineData(@"C:\Users\me\AppData\Local\Programs\Python\Python312\Scripts", "Python 3.12")]
    [InlineData(@"C:\Program Files\nodejs", "Node.js")]
    [InlineData(@"C:\Program Files (x86)\Common Files\Oracle\Java\javapath", "Java")]
    [InlineData(@"C:\Users\me\AppData\Local\Programs\Microsoft VS Code\bin", "Visual Studio Code")]
    [InlineData(@"C:\Program Files\Acme Widgets\bin", "Acme Widgets")]
    [InlineData(@"C:\Users\me\AppData\Local\Programs\FooTool", "FooTool")]
    [InlineData(@"C:\Random\Folder", null)]
    public void Guesses_app_from_folder(string path, string? expected)
    {
        Assert.Equal(expected, AppInference.Guess(path));
    }
}
