using System;
using System.Runtime.InteropServices;

namespace ZeroTrace.Core.Execution
{
    public static class BootTimeDeleter
    {
        private const int MOVEFILE_DELAY_UNTIL_REBOOT = 0x00000004;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool MoveFileEx(string lpExistingFileName, string? lpNewFileName, int dwFlags);

        /// <summary>
        /// যেসব ফাইল বা ফোল্ডার কার্নেল লক থাকার কারণে তাৎক্ষণিক ডিলিট হয় না, সেগুলো পরবর্তী রিবুটে ডিলিটের জন্য সিডিউল করে।
        /// </summary>
        public static bool ScheduleDeleteOnReboot(string targetPath)
        {
            try
            {
                return MoveFileEx(targetPath, null, MOVEFILE_DELAY_UNTIL_REBOOT);
            }
            catch
            {
                return false;
            }
        }
    }
}
