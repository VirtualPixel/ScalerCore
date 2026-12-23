using System.Collections.Generic;
using HarmonyLib.Tools;
using ScalerCore.Utilities;
using Xunit;

namespace ScalerCore.Tests
{
    public class FieldByNameTests
    {
        class Base { private int _hidden = 1; public int Hidden => _hidden; }
        class Derived : Base { public int shown = 2; }

        [Fact]
        public void AMissingFieldReturnsNullAndWarnsNobody()
        {
            var heard = new List<string>();
            void Listen(object? _, Logger.LogEventArgs e) => heard.Add(e.Message);
            var filter = Logger.ChannelFilter;
            Logger.ChannelFilter = Logger.LogChannel.All;
            Logger.MessageReceived += Listen;
            try
            {
                Assert.Null(FieldByName.Find(typeof(Derived), "feetTransform"));
            }
            finally
            {
                Logger.MessageReceived -= Listen;
                Logger.ChannelFilter = filter;
            }
            Assert.Empty(heard);
        }

        [Fact]
        public void FindsAFieldOnTheTypeAndAPrivateOneOnItsBase()
        {
            Assert.NotNull(FieldByName.Find(typeof(Derived), "shown"));
            Assert.NotNull(FieldByName.Find(typeof(Derived), "_hidden"));
        }
    }
}
