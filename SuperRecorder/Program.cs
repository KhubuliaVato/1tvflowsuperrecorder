using System;
using System.IO;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main()
    {
        // ერთი ინსტანცია — ორი პროგრამა ერთსა და იმავე hotkey-ებს ვერ გაიყოფდა
        using var single = new System.Threading.Mutex(true, @"Local\SuperRecorder.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            MessageBox.Show("Super Recorder უკვე გაშვებულია (შეამოწმე ტრეი).",
                "Super Recorder", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // გლობალური შეცდომების დაჭერა — რომ აპლიკაცია "ჩუმად" აღარ კვდებოდეს
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            LogError(e.ExceptionObject as Exception, "AppDomain");
        Application.ThreadException += (s, e) =>
            LogError(e.Exception, "ThreadException");
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        try
        {
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // ვრთავთ მთავარ ფანჯარას
            Application.Run(new MainWindow());
        }
        catch (Exception ex)
        {
            LogError(ex, "Main");
        }
    }

    static void LogError(Exception? ex, string source)
    {
        try
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                "SuperRecorder_error.txt");
            File.AppendAllText(path, $"[{DateTime.Now}] ({source})\n{ex}\n\n");
        }
        catch { }

        try
        {
            MessageBox.Show(ex?.ToString() ?? "Unknown error",
                "Super Recorder — შეცდომა", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch { }
    }
}