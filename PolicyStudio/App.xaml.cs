using Uno.Resizetizer;

namespace PolicyStudio;

public partial class App : Application
{
    public App()
    {
        this.InitializeComponent();
    }

    /// <summary>App-wide service provider (minimal hosting; no navigation extensions — single page app).</summary>
    public static IServiceProvider? Services { get; private set; }

    protected Window? MainWindow { get; private set; }
    protected IHost? Host { get; private set; }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var builder = this.CreateBuilder(args)
            .Configure(host => host
                .ConfigureServices((context, services) =>
                {
                    services.AddSingleton<IRuleCatalogService, RuleCatalogService>();
                    services.AddSingleton<RuleEvaluator>();
                }));

        MainWindow = builder.Window;
        Host = builder.Build();
        Services = Host.Services;

        MainWindow.SetWindowIcon();
        MainWindow.Content = new MainPage();
        MainWindow.Activate();
    }
}
