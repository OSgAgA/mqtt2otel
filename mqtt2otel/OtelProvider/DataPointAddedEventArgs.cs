using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// The event args for the <see cref="OtelMetricBuffer.DataPointAdded"/> event.
    /// </summary>
    /// <param name="isAsync">A value indicating whether the used instrument is async.</param>
    /// <param name="count">The current data point count.</param>
    public class DataPointAddedEventArgs(bool isAsync, int count)
    {
        /// <summary>
        /// A value indicating whether the used instrument is async.
        /// </summary>
        public bool IsAsync = isAsync;

        /// <summary>
        /// The current data point count.
        /// </summary>
        public int Count = count;
    }
}
