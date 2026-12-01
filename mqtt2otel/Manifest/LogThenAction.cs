using mqtt2otel.Helper;
using mqtt2otel.Parser;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.Manifest
{
    public class LogThenAction : ThenAction<OtelLoggingRule>
    {
        /// <summary>
        /// Applies the action on a given rule.
        /// </summary>
        /// <param name="rule">The otel trace rule, to which the actions should be applied.</param>
        /// <param name="embeddedParser">The embedded expression parser.</param>   
        /// <param name="context">The current parsing context.</param>
        public override void Apply(OtelLoggingRule rule, IEmbeddedExpressionParser embeddedParser, ParsingContext context)
        {
        }
    }
}
