using System;
using System.Windows.Forms;

namespace Practice7
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            ApplicationConfiguration.Initialize();

            // Важно: запускаем именно форму с игрой.
            Application.Run(new GameForm());
        }
    }
}