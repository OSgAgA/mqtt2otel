using mqtt2otel.Helper;
using mqtt2otel.Parser;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.Manifest
{
    public class MetricThenAction : ThenAction<OtelMeasurement>
    {
        /// <summary>
        /// Gets or sets the unit, that should be set to the resulting object. Set to null to keep the original value.
        /// </summary>
        public string? Unit { get; set; }

        /// <summary>
        /// Gets or sets the name formatter, that should be set to the resulting object. Set to null to keep the original value.
        /// </summary>
        public string? NameFormatter { get; set; }

        /// <summary>
        /// Gets or sets the value converter, that should be set to the resulting object. Set to null to keep the original value.
        /// </summary>
        public string? ValueConverter { get; set; }

        /// <summary>
        /// Gets or sets the signal type, that should be set to the resulting object. Set to null to keep the original value.
        /// </summary>
        public SignalDataType? SignalDataType { get; set; }

        /// <summary>
        /// Gets or sets the metric instrument. Set to null to keep the original value.
        /// </summary>
        public OtelMetricInstrument? Instrument { get; set; }

        /// <summary>
        /// Applies the action on a given rule.
        /// </summary>
        /// <param name="measurement">The otel measurement, to which the action should be applied.</param>
        /// <param name="parser">The embedded expression parser.</param>   
        /// <param name="context">The current parsing context.</param>
        public override void Apply(OtelMeasurement measurement, IEmbeddedExpressionParser parser, ParsingContext context)
        {
            this.ApplyBaseLogic(measurement, parser, context);

            measurement.Unit = this.Unit == null ? measurement.Unit : parser.Expand(this.Unit, context);
            measurement.NameFormatter = this.NameFormatter ?? measurement.NameFormatter;
            measurement.ValueConverter = this.ValueConverter ?? measurement.ValueConverter;
            measurement.Description = this.Description == null ? measurement.Description : parser.Expand(this.Description, context);
            measurement.Instrument = this.Instrument ?? measurement.Instrument;
        }
    }
}
