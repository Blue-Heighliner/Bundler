namespace BlueHeighliner.Bundler;

/// <summary>
/// Registers everything the app is made of.
/// </summary>
internal static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers the services of the engine, the bundle definitions and the log.
        /// </summary>
        /// <param name="bundlesDirectory">The folder with the bundle files, or <see langword="null" /> for <c>Bundles</c> next to the executable.</param>
        /// <param name="log">The log lines go to: <see cref="ConsoleLog" /> for the command line, the window's own log otherwise.</param>
        /// <param name="recipesDirectory">The folder with the bundle recipes, or <see langword="null" /> for <c>Recipes</c> next to the executable.</param>
        /// <returns>The same collection.</returns>
        public IServiceCollection AddBundler(Func<IServiceProvider, ILog> log, string? bundlesDirectory = null, string? recipesDirectory = null)
        {
            services.AddSingleton(provider => log(provider));
            services.AddSingleton<ILogFormat, LogFormat>();
            services.AddSingleton<IMachine, Machine>();
            services.AddSingleton<IPaths>(provider => new Paths(provider.GetRequiredService<IMachine>(), bundlesDirectory, recipesDirectory));
            services.AddSingleton<IResources, Resources>();
            services.AddSingleton<IHashing, Hashing>();
            services.AddSingleton<IProcessRunner, ProcessRunner>();
            services.AddSingleton<IUsers, Users>();
            services.AddSingleton<IStateStore, StateStore>();
            services.AddSingleton<IBundleSigning, BundleSigning>();
            services.AddSingleton<IBundleArchive, BundleArchive>();
            services.AddSingleton<IBundleFiles, BundleFiles>();
            services.AddSingleton<IScriptDocuments, ScriptDocuments>();
            services.AddSingleton<IScriptRunner, ScriptRunner>();
            services.AddSingleton<IScriptSystems, ScriptSystems>();
            services.AddSingleton<ICompatibility, Compatibility>();
            services.AddSingleton<IInstalledScripts, InstalledScripts>();
            services.AddSingleton<IRecipeBuilder, RecipeBuilder>();
            services.AddSingleton<IScriptedBundles, ScriptedBundles>();
            services.AddSingleton<IBundleCatalog, BundleCatalog>();
            services.AddSingleton<IBundleEngine, BundleEngine>();
            services.AddSingleton<IElevator, Elevator>();
            services.AddSingleton<IByteSizes, ByteSizes>();
            services.AddSingleton<ICommandLine, CommandLine>();
            return services;
        }
    }
}
