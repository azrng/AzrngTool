using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using AzrngTools.Tests.TestDoubles;
using AzrngTools.ViewModels.Encode;
using AzrngTools.Views.Encode;

namespace AzrngTools.Tests.Views;

[Collection("AvaloniaHeadlessRegression")]
public class Base64ToImagePageViewTests
{
    [Theory]
    [InlineData("不是 Base64")]
    [InlineData("aGVsbG8=")]
    public async Task Size_badge_tracks_conversion_clear_and_failure(string invalidInput)
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(ImageTestApplication));
        await session.Dispatch(async () =>
        {
            var vm = new Base64ToImagePageViewModel(new TestMessageService(), TestPageInputStores.Create());
            var view = new Base64ToImagePageView { DataContext = vm };
            var window = new Window { Width = 1280, Height = 860, Content = view };
            window.Show();
            try
            {
                window.UpdateLayout();
                var badge = view.GetVisualDescendants().OfType<Border>()
                    .Single(border => border.Classes.Contains("badge-pill"));
                var size = badge.GetVisualDescendants().OfType<TextBlock>().Single();
                Assert.Equal(string.Empty, size.Text);
                Assert.False(badge.IsVisible);

                const string png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aD1sAAAAASUVORK5CYII=";
                async Task ConvertImage()
                {
                    vm.Base64String = png;
                    await vm.ConvertToImageCommand.ExecuteAsync(null);
                    window.UpdateLayout();
                    Assert.True(vm.HasImage);
                    Assert.True(badge.IsVisible);
                    Assert.Equal($"大小 {Convert.FromBase64String(png).Length} 字节", size.Text);
                }

                await ConvertImage();
                vm.ClearCommand.Execute(null);
                window.UpdateLayout();
                Assert.Equal(string.Empty, size.Text);
                Assert.False(badge.IsVisible);
                Assert.Null(vm.PreviewImage);

                await ConvertImage();
                vm.Base64String = invalidInput;
                await vm.ConvertToImageCommand.ExecuteAsync(null);
                window.UpdateLayout();
                Assert.False(vm.HasImage);
                Assert.False(badge.IsVisible);
                Assert.Equal(string.Empty, size.Text);
                Assert.Null(vm.PreviewImage);
            }
            finally
            {
                vm.ClearCommand.Execute(null);
                window.Close();
            }
        }, CancellationToken.None);
    }

    private sealed class ImageTestApplication : Application
    {
        public override void Initialize()
        {
            Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://AzrngTools/"))
            {
                Source = new Uri("avares://AzrngTools/Styles/DesignTokens.axaml")
            });
            Styles.Add(new FluentTheme());
        }
    }
}
