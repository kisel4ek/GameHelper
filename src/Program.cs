using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GameHelper
{
    internal static class Program
    {
        private static Mutex _instanceMutex;

        /// <summary>Точность системного таймера 1 мс — иначе анимации не держат 60 FPS.</summary>
        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint period);

        [DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint period);

        [STAThread]
        private static void Main()
        {
            bool createdNew = false;
            _instanceMutex = new Mutex(true, "Local\\GameHelper_7E0A4D1C", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show(
                    "GameHelper уже запущен.\nОткройте его на панели задач или в трее.",
                    "GameHelper",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                ShowError(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                ShowError(e.ExceptionObject as Exception);
            };

            timeBeginPeriod(1);
            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
            finally
            {
                timeEndPeriod(1);
                if (_instanceMutex != null)
                {
                    try { _instanceMutex.ReleaseMutex(); }
                    catch { }
                    _instanceMutex.Dispose();
                }
            }
        }

        private static void ShowError(Exception ex)
        {
            string message = ex == null ? "Неизвестная ошибка." : ex.Message;
            try
            {
                Directory.CreateDirectory(ConfigStore.Folder);
                File.AppendAllText(
                    Path.Combine(ConfigStore.Folder, "error.log"),
                    DateTime.Now.ToString() + "\r\n" + (ex == null ? message : ex.ToString()) + "\r\n\r\n");
            }
            catch
            {
            }
            MessageBox.Show(
                "GameHelper столкнулся с ошибкой.\n\n" + message,
                "GameHelper",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}