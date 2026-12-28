namespace ClocView.Tests;

using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

using ClocView.Behaviors;
using ClocView.Services;
using ClocView.Views;

using Microsoft.Xaml.Behaviors;

using Xunit;

public sealed class GridDeletionTests
{
    private static readonly string[] Languages = ["z", "a", "b", "d"];

    [Theory]
    [InlineData("b", "d")]
    [InlineData("z", "d")]
    public async Task DeletionSelectsNeighborInDisplayedOrder(string selected, string expected)
    {
        var completed = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => completed.SetResult(Record.Exception(() =>
        {
            using var model = new MainWindowViewModel();
            foreach (var language in Languages)
            {
                model.Records.Add(new ClocRecord { Language = language });
            }
            var grid = new DataGrid { ItemsSource = model.Records, CanUserAddRows = false };
            grid.Items.SortDescriptions.Add(new SortDescription(nameof(ClocRecord.Language), ListSortDirection.Ascending));
            grid.SelectedItem = model.Records.Single(record => record.Language == selected);
            var behavior = new DataGridDeleteKeyBehavior { DeleteCommand = model.DeleteCommand };
            Interaction.GetBehaviors(grid).Add(behavior);
            try
            {
                using var source = new HwndSource(new HwndSourceParameters("ClocView test") { WindowStyle = 0, Width = 1, Height = 1 });
                grid.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Delete)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent
                });
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle, TestContext.Current.CancellationToken);
                Assert.Equal(expected, Assert.IsType<ClocRecord>(grid.SelectedItem).Language);
                Assert.DoesNotContain(model.Records, record => record.Language == selected);
            }
            finally
            {
                Interaction.GetBehaviors(grid).Remove(behavior);
            }
        })));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.Null(await completed.Task.ConfigureAwait(true));
    }
}
