using Microsoft.UI;
using Microsoft.Windows.Storage.Pickers;
using TimelapseMaker.Core;

namespace TimelapseMaker;

internal static class Pickers
{
    public static async Task<string?> FolderAsync(WindowId window, PickerLocationId start = PickerLocationId.PicturesLibrary) =>
        (await new FolderPicker(window) { SuggestedStartLocation = start }.PickSingleFolderAsync())?.Path;

    public static async Task<List<string>> ImagesAsync(WindowId window)
    {
        var picker = new FileOpenPicker(window) { ViewMode = PickerViewMode.Thumbnail, SuggestedStartLocation = PickerLocationId.PicturesLibrary };
        foreach (var ext in ImageScanner.Extensions) picker.FileTypeFilter.Add(ext);
        return (await picker.PickMultipleFilesAsync()).Select(f => f.Path).ToList();
    }
}
