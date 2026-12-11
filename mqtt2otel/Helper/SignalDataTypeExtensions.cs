using mqtt2otel.Manifest;
using MQTTnet.Extensions.ManagedClient;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.Helper
{
    /// <summary>
    /// Extension methods for <see cref="SignalDataType"/> enum.
    /// </summary>
    public static class SignalDataTypeExtensions
    {
        /// <summary>
        /// Tests whether the signal data type represents a floating point value.
        /// </summary>
        /// <param name="signalDataType">The data type to test against.</param>
        /// <returns>True, if the data type represesents a floating point value.</returns>
        public static bool IsFloatingPoint(this SignalDataType signalDataType)
        {
            return (signalDataType == SignalDataType.Decimal || signalDataType == SignalDataType.Double || signalDataType == SignalDataType.Float);
        }

        /// <summary>
        /// Tests whether the signal data type represents an integer value.
        /// </summary>
        /// <param name="signalDataType">The data type to test against.</param>
        /// <returns>True, if the data type represesents an integer value.</returns>
        public static bool IsInteger(this SignalDataType signalDataType)
        {
            return (signalDataType == SignalDataType.Int || signalDataType == SignalDataType.Long);
        }
    }
}
