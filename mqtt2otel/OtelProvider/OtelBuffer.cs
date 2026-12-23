using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// The base class for all open telemetry buffers.
    /// </summary>
    public class OtelBuffer
    {

        /// <summary>
        /// Ensures that no two threads access the buffer at the same time.
        /// 
        /// A SemaphoreSlim is used as this is working well with async await pattern and avoids unsynchronized block.
        /// </summary>
        protected SemaphoreSlim accessGate = new(1);

        /// <summary>
        /// Blocks the buffer.
        /// </summary>
        public async Task Block()
        {
            await this.accessGate.WaitAsync();
        }

        /// <summary>
        /// Unblocks the buffer.
        /// </summary>
        public void Unblock()
        {
            this.accessGate.Release();
        }

    }
}
