using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using Playnite.SDK;

namespace RecompNite.Tests.Playnite
{
    // answers the dialogs a flow shows; any dialog the test did not script fails the test
    public class FakeDialogs : IDialogsFactory
    {
        public List<string> Shown { get; } = new List<string>();
        public MessageBoxResult Answer { get; set; } = MessageBoxResult.No;
        public Queue<string> Folders { get; } = new Queue<string>();
        public Queue<string> Files { get; } = new Queue<string>();
        // titles of the options to pick, in order
        public Queue<string> Choices { get; } = new Queue<string>();
        // runs a progress dialog's async work at once instead of failing the test
        public bool RunsProgress { get; set; }

        public MessageBoxResult ShowErrorMessage(string messageBoxText) => Show(messageBoxText);
        public MessageBoxResult ShowErrorMessage(string messageBoxText, string caption) => Show(messageBoxText);
        public MessageBoxResult ShowMessage(string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon) => Show(messageBoxText, Answer);
        public MessageBoxResult ShowMessage(string messageBoxText, string caption, MessageBoxButton button) => Show(messageBoxText, Answer);
        public MessageBoxResult ShowMessage(string messageBoxText, string caption) => Show(messageBoxText);
        public MessageBoxResult ShowMessage(string messageBoxText) => Show(messageBoxText);
        public string SelectFolder() => Folders.Count > 0 ? Folders.Dequeue() : null;
        public string SelectFile(string filter) => Files.Count > 0 ? Files.Dequeue() : null;

        private MessageBoxResult Show(string text, MessageBoxResult result = MessageBoxResult.OK)
        {
            Shown.Add(text);
            return result;
        }

        public MessageBoxOption ShowMessage(string messageBoxText, string caption, MessageBoxImage icon, List<MessageBoxOption> options)
        {
            if (Choices.Count == 0) throw Unscripted();
            Shown.Add(messageBoxText);
            var title = Choices.Dequeue();
            return options.Find(o => o.Title == title) ?? throw new InvalidOperationException("No option " + title);
        }
        public string SelectFolder(string initialDir) => SelectFolder();
        public string SelectFile(string filter, string initialDir) => throw Unscripted();
        public List<string> SelectFiles(string filter, string initialDir) => throw Unscripted();
        public string SelectIconFile(string initialDir) => throw Unscripted();
        public string SelectImagefile(string initialDir) => throw Unscripted();
        public string SaveFile(string filter, string initialDir) => throw Unscripted();
        public string SaveFile(string filter, bool promptOverwrite, string initialDir) => throw Unscripted();
        public List<string> SelectFiles(string filter) => throw Unscripted();
        public string SelectIconFile() => throw Unscripted();
        public string SelectImagefile() => throw Unscripted();
        public string SaveFile(string filter) => throw Unscripted();
        public string SaveFile(string filter, bool promptOverwrite) => throw Unscripted();
        public StringSelectionDialogResult SelectString(string messageBoxText, string caption, string defaultInput) => throw Unscripted();
        public StringSelectionDialogResult SelectString(string messageBoxText, string caption, string defaultInput, List<MessageBoxToggle> options) => throw Unscripted();
        public void ShowSelectableString(string messageBoxText, string caption, string defaultInput) => throw Unscripted();
        public ImageFileOption ChooseImageFile(List<ImageFileOption> files, string caption = null, double itemWidth = 240, double itemHeight = 180) => throw Unscripted();
        public GenericItemOption ChooseItemWithSearch(List<GenericItemOption> items, Func<string, List<GenericItemOption>> searchFunction, string defaultSearch = null, string caption = null) => throw Unscripted();
        public GlobalProgressResult ActivateGlobalProgress(Action<GlobalProgressActionArgs> progresAction, GlobalProgressOptions progressOptions) => throw Unscripted();
        public GlobalProgressResult ActivateGlobalProgress(Func<GlobalProgressActionArgs, Task> progresAction, GlobalProgressOptions progressOptions)
        {
            if (!RunsProgress) throw Unscripted();
            try { progresAction(new GlobalProgressActionArgs(null, null, System.Threading.CancellationToken.None)).GetAwaiter().GetResult(); }
            catch (Exception ex) { return new GlobalProgressResult(false, false, ex); }
            return new GlobalProgressResult(true, false, null);
        }
        public Window CreateWindow(WindowCreationOptions options) => throw Unscripted();
        public Window GetCurrentAppWindow() => throw Unscripted();

        private static Exception Unscripted() => new InvalidOperationException("The test did not expect this dialog.");
    }
}
