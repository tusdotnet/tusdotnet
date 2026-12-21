using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using Xunit;

namespace tusdotnet.test.Tests
{
    public class ProtocolHandlerRegistrationTests
    {
        [Fact]
        public void Registers_The_Protocol_Handler()
        {
            using var provider = CreateProvider();

            using var scope = provider.CreateScope();

            scope.ServiceProvider.GetService<ITusProtocolHandler>().ShouldNotBeNull();
        }

        [Fact]
        public async Task The_Configuration_Is_Created_Once_Per_Scope()
        {
            var creations = 0;
            using var provider = CreateProvider(async _ =>
            {
                await Task.Yield();
                creations++;
                return new DefaultTusConfiguration { Store = Substitute.For<ITusStore>() };
            });

            using var scope1 = provider.CreateScope();
            using var scope2 = provider.CreateScope();

            var factory1 = scope1.ServiceProvider.GetRequiredService<TusConfigurationFactory>();
            var first = await factory1.GetConfigurationAsync();
            var second = await factory1.GetConfigurationAsync();

            var config2 = await scope2
                .ServiceProvider.GetRequiredService<TusConfigurationFactory>()
                .GetConfigurationAsync();

            first.ShouldBeSameAs(second);
            first.ShouldNotBeSameAs(config2);
            creations.ShouldBe(2);
        }

        [Fact]
        public async Task Scoped_Dependencies_Can_Be_Used_When_Creating_The_Configuration()
        {
            var services = new ServiceCollection();
            services.AddScoped<ScopedDependency>();
            services
                .AddTus()
                .WithConfiguration(async provider =>
                {
                    await Task.Yield();
                    return new DefaultTusConfiguration
                    {
                        Store = provider.GetRequiredService<ScopedDependency>().Store,
                    };
                });

            using var provider = services.BuildServiceProvider();
            using var scope1 = provider.CreateScope();
            using var scope2 = provider.CreateScope();

            var config1 = await scope1
                .ServiceProvider.GetRequiredService<TusConfigurationFactory>()
                .GetConfigurationAsync();
            var config2 = await scope2
                .ServiceProvider.GetRequiredService<TusConfigurationFactory>()
                .GetConfigurationAsync();

            var dependency1 = scope1.ServiceProvider.GetRequiredService<ScopedDependency>();
            var dependency2 = scope2.ServiceProvider.GetRequiredService<ScopedDependency>();

            config1.Store.ShouldBeSameAs(dependency1.Store);
            config2.Store.ShouldBeSameAs(dependency2.Store);
            config1.Store.ShouldNotBeSameAs(config2.Store);
        }

        [Fact]
        public void Throws_If_No_Configuration_Is_Registered()
        {
            var services = new ServiceCollection();
            services.AddTus();

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            Should.Throw<TusConfigurationException>(() =>
                scope.ServiceProvider.GetRequiredService<ITusProtocolHandler>()
            );
        }

        [Fact]
        public async Task Throws_If_The_Configuration_Factory_Returns_Null()
        {
            using var provider = CreateProvider(async _ =>
            {
                await Task.Yield();
                return null;
            });

            using var scope = provider.CreateScope();
            var factory = scope.ServiceProvider.GetRequiredService<TusConfigurationFactory>();

            await Should.ThrowAsync<TusConfigurationException>(() =>
                factory.GetConfigurationAsync()
            );
        }

        private static ServiceProvider CreateProvider()
        {
            return CreateProvider(_ =>
                Task.FromResult(new DefaultTusConfiguration { Store = Substitute.For<ITusStore>() })
            );
        }

        private static ServiceProvider CreateProvider(
            Func<IServiceProvider, Task<DefaultTusConfiguration>> configurationFactory
        )
        {
            var services = new ServiceCollection();
            services.AddTus().WithConfiguration(configurationFactory);
            return services.BuildServiceProvider();
        }

        private class ScopedDependency
        {
            public ITusStore Store { get; } = Substitute.For<ITusStore>();
        }
    }
}
