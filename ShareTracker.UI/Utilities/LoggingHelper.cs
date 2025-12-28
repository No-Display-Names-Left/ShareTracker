using System;
using Serilog;

namespace ShareTracker.UI.Utilities
{
    public static class LoggingHelper
    {
        public static void LogException(Exception ex, string operation, params (string Key, object? Value)[] additionalProperties)
        {
            try
            {
                var user = Environment.UserName ?? "unknown";
                var logger = Log.ForContext("User", user).ForContext("Operation", operation);

                foreach (var (k, v) in additionalProperties)
                {
                    logger = logger.ForContext(k, v, destructureObjects: true);
                }

                logger.Error(ex, "Exception during {Operation}");
            }
            catch
            {
                // Swallow - logging helper must not throw
            }
        }
    }
}
