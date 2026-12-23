using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Playwright;
using mqtt2otel.Manifest;
using mqtt2otel.ManifestExplorer.Tests.Helper;
using mqtt2otel.Metadata;
using mqtt2otel.Shared;
using mqtt2otel.Stores;
using System.Drawing;
using Xunit.Internal;
using static System.Net.Mime.MediaTypeNames;

namespace mqtt2otel.ManifestExplorer.Tests.JsonTestCases
{
    /// <summary>
    /// Tests all examples that are available to the explorer.
    /// </summary>
    public class JsonTestsBase : PageTestBase, IClassFixture<ManifestExplorerFactory>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="JsonTestsBase"/> class.
        /// </summary>
        /// <param name="factory"></param>
        public JsonTestsBase(ManifestExplorerFactory factory) : base(factory) { }

        /// <summary>
        /// For all available examples:
        /// 
        /// STEP 1:
        ///     If example is on example page: open home --ClickStartWithExample--> ExamplePage --ClickExampleLink--> Explorer
        ///                              else: open Explorer with example id.
        ///     
        /// STEP 2:
        ///     Tests if all setup information is set correctly in the UI.
        ///     
        /// STEP 3:
        ///     If example links are available, then tests if all the links appear with the right description and navigates to the links.
        ///     
        /// STEP 4:
        ///     Clicks the apply button.
        ///     
        /// STEP 5:
        ///     Tests if the expected results are shown on the UI.
        /// </summary>
        /// <param name="testCase">The case to be tested.</param>        
        public async Task RunJsonTestCase(UITestSettings settings, string id)
        {
            // Arrange  
            await this.Initialize(settings, id);
            var testCase = TestCaseData.GetById(id);

            // Act and assert
            await this.NavigateToExplorerWithExample(testCase);

            await CheckDocumentationLinks(testCase);

            await ExpectManifestEditor(testCase.Setup.Manifest);

            for (int i = 0; i < testCase.ExpectedResults.Count; i++)
            {
                await CheckExampleSetup(testCase.Setup.MqttData[i]);

                await this.Page.GetByTestId("button-apply").ClickAsync();

                await Task.Delay(500); // Ensure, that animation is completed and data is fully updated, before continuing.

                await CheckTestResults(testCase.ExpectedResults[i]);
            }
        }

        /// <summary>
        /// Tests if the expected results are shown on the UI.
        /// </summary>
        /// <param name="result">The expected test result.</param>
        private async Task CheckTestResults(ExpectedTestResult result)
        {
            // Check result headers
            var logResultsHeader = this.Page.GetByTestId("result-container").GetByRole(AriaRole.Tab).Nth(2);
            await Expect(logResultsHeader).ToHaveTextAsync($"Logs ({result.Logs.Count})", new LocatorAssertionsToHaveTextOptions() { Timeout = 10000 });

            var metricsResultHeader = this.Page.GetByTestId("result-container").GetByRole(AriaRole.Tab).Nth(1);
            await Expect(metricsResultHeader).ToHaveTextAsync($"Metrics ({result.Metrics.Count})");

            var spanResultHeader = this.Page.GetByTestId("result-container").GetByRole(AriaRole.Tab).Nth(3);
            await Expect(spanResultHeader).ToHaveTextAsync($"Spans ({result.Spans.Count})");

            var errorResultHeader = this.Page.GetByTestId("result-container").GetByRole(AriaRole.Tab).Nth(0);
            await Expect(errorResultHeader).ToHaveTextAsync($"Errors (0)");

            // Check test results
            if (result.Metrics.Count > 0)
            {
                await metricsResultHeader.ClickAsync();
                await CheckMetricResults(result.Metrics);
            }

            if (result.Logs.Count > 0)
            {
                await logResultsHeader.ClickAsync();
                await CheckLogResults(result.Logs);
            }

            if (result.Spans.Count > 0)
            {
                await spanResultHeader.ClickAsync();
                await CheckSpanResults(result.Spans);
            }

            var internalResultHeader = this.Page.GetByTestId("result-container").GetByRole(AriaRole.Tab).Nth(4);
            await internalResultHeader.ClickAsync();
            await CheckInternalStateResults(result.State);
        }

        /// <summary>
        /// Checks if all expected span results for the current test case are available on the UI.
        /// 
        /// The span data must be visible on the UI for this step.
        /// </summary>
        /// <param name="expectedSpans">The epected span results.</param>
        private async Task CheckSpanResults(List<SpanTestData> expectedSpans)
        {
            var spanResultsContainer = this.Page.GetByTestId("span-result-container");
            var spanItemContainer = spanResultsContainer.GetByTestId("span-item-container");

            await Iterate(spanItemContainer, expectedSpans, "span-entry", async (span, locator) =>
            {
                await Expect(locator.GetByTestId("span-traceId")).ToHaveTextAsync(span.TraceId);
                await Expect(locator.GetByTestId("span-spanId")).ToHaveTextAsync(span.SpanId);
                await Expect(locator.GetByTestId("span-name")).ToHaveTextAsync(span.Name);
                await Expect(locator.GetByTestId("span-kind")).ToHaveTextAsync(span.Kind);
                await Expect(locator.GetByTestId("span-status")).ToHaveTextAsync(span.Status);

                await this.Iterate(locator, span.Attributes, "attribute", async (tag, locator) =>
                {
                    await Expect(locator.GetByTestId("attribute-key")).ToHaveTextAsync(tag.Key);
                    await Expect(locator.GetByTestId("attribute-value")).ToHaveTextAsync(tag.Value?.ToString() ?? string.Empty);
                });

                await Iterate(spanItemContainer.GetByTestId("span-event-container"), span.Events, "span-event-entry", async (evt, locator) =>
                {
                    await Expect(locator.GetByTestId("span-event-name")).ToHaveTextAsync(evt.Name);

                    await this.Iterate(locator, evt.Attributes, "attribute", async (tag, locator) =>
                    {
                        await Expect(locator.GetByTestId("attribute-key")).ToHaveTextAsync(tag.Key);
                        await Expect(locator.GetByTestId("attribute-value")).ToHaveTextAsync(tag.Value?.ToString() ?? string.Empty);
                    });
                });

                await Iterate(spanItemContainer.GetByTestId("span-links-container"), span.Links, "span-link-entry", async (link, locator) =>
                {
                    await this.Iterate(locator, link.Tags ?? new List<KeyValuePair<string, object?>>(), "attribute", async (tag, locator) =>
                    {
                        await Expect(locator.GetByTestId("attribute-key")).ToHaveTextAsync(tag.Key);
                        await Expect(locator.GetByTestId("attribute-value")).ToHaveTextAsync(tag.Value?.ToString() ?? string.Empty);
                    });
                });
            });
        }

        /// <summary>
        /// Checks if all expected internal state results for the current test case are available on the UI.
        /// 
        /// The internal state data must be visible on the UI for this step.
        /// </summary>
        /// <param name="expectedState">The epected metric results.</param>
        private async Task CheckInternalStateResults(InternalState expectedState)
        {
            await CheckInternalStateResultsForSpans(expectedState.Spans);
            await CheckInternalStateResultsForSpanContexts(expectedState.SpanContexts);
        }

        /// <summary>
        /// Checks the internal state results for spans.
        /// </summary>
        /// <param name="expectedSpans">The expected spans.</param>
        private async Task CheckInternalStateResultsForSpans(List<OtelSpan> expectedSpans)
        {
            var spanHeader = this.Page.GetByTestId("internal-state-spans-header");
            await Expect(this.Page.GetByTestId("internal-state-spans-header-text")).ToHaveTextAsync($"Internal spans ({expectedSpans.Count})");

            await spanHeader.ClickAsync(); // Make span results visible.

            var spanContainer = this.Page.GetByTestId("internal-state-span-container");

            await Iterate(spanContainer, expectedSpans, "internal-state-span-item-container", async (span, itemContainer) =>
            {
                var spanEntry = itemContainer.GetByTestId("internal-state-span-entry");

                await Expect(spanEntry.GetByTestId("internal-state-span-id")).ToHaveTextAsync(span.Id);
                var expectedName = string.IsNullOrWhiteSpace(span.Name) ? "NULL" : span.Name;

                await Expect(spanEntry.GetByTestId("internal-state-span-name")).ToHaveTextAsync(expectedName);
                await Expect(spanEntry.GetByTestId("internal-state-span-parent")).ToHaveTextAsync(span.Parent ?? "NULL");
                await Expect(spanEntry.GetByTestId("internal-state-span-kind")).ToHaveTextAsync(span.Kind?.ToString() ?? "NULL");
                await Expect(spanEntry.GetByTestId("internal-state-span-status")).ToHaveTextAsync(span.Status?.ToString() ?? "NULL");

                await this.Iterate(spanEntry, span.Attributes.Where(attribute => !attribute.IsInternal), "attribute", async (tag, locator) =>
                {
                    await Expect(locator.GetByTestId("attribute-key")).ToHaveTextAsync(tag.Key);
                    await Expect(locator.GetByTestId("attribute-value")).ToHaveTextAsync(tag.Value?.ToString() ?? string.Empty);
                });

                await Iterate(itemContainer.GetByTestId("internal-state-span-event-container"), span.Events, "internal-state-span-event-entry", async (evt, locator) =>
                {
                    await Expect(locator.GetByTestId("internal-state-span-event-name")).ToHaveTextAsync(evt.Name);

                    await this.Iterate(locator, evt.Attributes.Where(attribute => !attribute.IsInternal), "attribute", async (tag, locator) =>
                    {
                        await Expect(locator.GetByTestId("attribute-key")).ToHaveTextAsync(tag.Key);
                        await Expect(locator.GetByTestId("attribute-value")).ToHaveTextAsync(tag.Value?.ToString() ?? string.Empty);
                    });
                });

                await Iterate(itemContainer.GetByTestId("internal-state-span-links-container"), span.LinkTo, "internal-state-span-links-entry", async (evt, locator) =>
                {
                    await this.Iterate(locator, evt.Attributes.Where(attribute => !attribute.IsInternal), "attribute", async (tag, locator) =>
                    {
                        await Expect(locator.GetByTestId("attribute-key")).ToHaveTextAsync(tag.Key);
                        await Expect(locator.GetByTestId("attribute-value")).ToHaveTextAsync(tag.Value?.ToString() ?? string.Empty);
                    });
                });
            });

            await spanHeader.ClickAsync(); // Hide span results again.
        }

        /// <summary>
        /// Checks the internal state results for span contexts.
        /// </summary>
        /// <param name="expectedContexts">The expected span contexts.</param>
        private async Task CheckInternalStateResultsForSpanContexts(List<OtelSpanContext> expectedContexts)
        {
            var contextHeader = this.Page.GetByTestId("internal-state-span-context-header");
            await Expect(this.Page.GetByTestId("internal-state-span-context-header-text")).ToHaveTextAsync($"Internal span contexts ({expectedContexts.Count})");

            await contextHeader.ClickAsync(); // Make span context results visible.

            var spanContainer = this.Page.GetByTestId("internal-state-span-context-container");

            await Iterate(spanContainer, expectedContexts, "internal-state-span-context-entry", async (ctx, itemContainer) =>
            {
                await Expect(itemContainer.GetByTestId("internal-state-span-context-id")).ToHaveTextAsync(ctx.Id);
                await Expect(itemContainer.GetByTestId("internal-state-span-context-span-id")).ToHaveTextAsync(ctx.SpanId ?? string.Empty);
                await Expect(itemContainer.GetByTestId("internal-state-span-context-trace-id")).ToHaveTextAsync(ctx.TraceId ?? string.Empty);
            });

            await contextHeader.ClickAsync(); // Hide span context results again.
        }

        /// <summary>
        /// Checks if all expected log results for the current test case are available on the UI.
        /// 
        /// The log result data must be visible on the UI for this step.
        /// </summary>
        /// <param name="expectedLogEntries">The expected log data.</param>
        private async Task CheckLogResults(List<LogTestData> expectedLogEntries)
        {
            var logResultContainer = this.Page.GetByTestId("log-result-container");

            await Iterate(logResultContainer, expectedLogEntries, "log-result-entry", async (log, locator) =>
            {
                await Expect(locator.GetByTestId("log-result-level")).ToHaveTextAsync(log.LogLevel.ToString());
                await Expect(locator.GetByTestId("log-result-body")).ToHaveTextAsync(log.Body ?? string.Empty);

                await Expect(locator.GetByTestId("log-result-traceId")).ToHaveTextAsync(log.TraceId ?? string.Empty);
                await Expect(locator.GetByTestId("log-result-spanId")).ToHaveTextAsync(log.SpanId ?? string.Empty);

                await this.Iterate(locator, log.Attributes.Where(tag => !tag.Key.StartsWith("otel_")), "attribute", async (tag, locator) =>
                {
                    await Expect(locator.GetByTestId("attribute-key")).ToHaveTextAsync(tag.Key);
                    await Expect(locator.GetByTestId("attribute-value")).ToHaveTextAsync(tag.Value?.ToString() ?? string.Empty);
                });
            });
        }

        /// <summary>
        /// If example links are available, then tests if all the links appear with the right description and navigates to the links.
        /// </summary>
        /// <param name="testCase">The current test case.</param>
        private async Task CheckDocumentationLinks(TestCaseData testCase)
        {
            var exampleLinksContainer = this.Page.GetByTestId("example-link-container");

            await Iterate(exampleLinksContainer, testCase.Links, "example-link-item", async (link, locator) =>
            {
                var linkLocator = locator.GetByTestId("example-link-entry");

                await Expect(linkLocator).ToHaveAttributeAsync("href", link.Value);
                await Expect(linkLocator).ToHaveTextAsync(link.Key);

                var url = await linkLocator.GetAttributeAsync("href") ?? "href returned <<null>>.";
                await this.IsLinkReachable(url);
            });
        }

        /// <summary>
        /// Tests if all setup information is set correctly in the UI.
        /// </summary>
        /// <param namee="data">The current test case.</param>
        private async Task CheckExampleSetup(MqttSetupData data)
        {
            await Expect(this.Page.GetByTestId("input-topic")).ToHaveValueAsync(data.Topic);

            await Expect(this.Page.GetByTestId("input-payload")).ToHaveValueAsync(data.Payload.Replace("\r", ""));

            var userPropertiesContainer = this.Page.GetByTestId("user-properties-container");

            await Iterate(userPropertiesContainer, data.UserProperties, "user-property-item-container", async (prop, propItem) =>
            {
                await Expect(propItem.GetByTestId("input-user-property-name")).ToHaveValueAsync(prop.Name);
                await Expect(propItem.GetByTestId("input-user-property-value")).ToHaveValueAsync(prop.Value);
            });
        }

        /// <summary>
        /// If example is on example page: open home --ClickStartWithExample--> ExamplePage --ClickExampleLink--> Explorer
            //                       else: open Explorer with example id.
        /// </summary>
        /// <param name="testCase">The current test case.</param>
        private async Task NavigateToExplorerWithExample(TestCaseData testCase)
        {
            if (testCase.Setup.CreateExample && this.Settings.Browser != BrowserEngine.Firefox)
            {
                await this.Page.GotoAsync(this.ServerAddress);
                await this.WaitForBlazorReadyAsync();
                await this.Page.GetByTestId("button-start-with-example").ClickAsync();
                await this.WaitForBlazorReadyAsync();

                var link = this.Page.Locator($"a[href$='exampleId={testCase.Setup.Id}']").First;

                await link.ClickAsync();
            }
            else
            {
                string uri = $"{this.ServerAddress}Explorer/?exampleId={testCase.Setup.Id}";
                await this.Page.GotoAsync(uri, new PageGotoOptions() { Timeout = 60000 });
            }

            await this.WaitForBlazorReadyAsync();
        }

        /// <summary>
        /// Checks if all expected metric results for the current test case are available on the UI.
        /// 
        /// The metric data must be visible on the UI for this step.
        /// </summary>
        /// <param name="expectedMetrics">The epected metric results.</param>
        private async Task CheckMetricResults(List<MetricTestData> expectedMetrics)
        {
            var metricResultsContainer = this.Page.GetByTestId("metric-result-container");

            await Iterate(metricResultsContainer, expectedMetrics, "metric-result-entry", async (metric, locator) =>
            {
                await Expect(locator.GetByTestId("metric-name")).ToHaveTextAsync(metric.Name);
                await Expect(locator.GetByTestId("metric-type")).ToHaveTextAsync(metric.MetricType.ToString());
                await Expect(locator.GetByTestId("metric-description")).ToHaveTextAsync(metric.Description);

                await Iterate(locator, metric.MetricPoints, "metric-point", async (point, locator) =>
                {
                    await Expect(locator.GetByTestId("metric-point-value")).ToHaveTextAsync(point.Value.ToString()!);
                    await Expect(locator.GetByTestId("metric-point-unit")).ToHaveTextAsync(metric.Unit.ToString()!);

                    await this.CheckAttributes(point.Tags, locator);
                });
            });
        }

        /// <summary>
        /// Checks whether all expected attributes exist. The order of the attributes is irrelevant.
        /// </summary>
        /// <param name="expected">The expected attributes.</param>
        /// <param name="locator">The locator containing the attribute div.</param>
        private async Task CheckAttributes(Dictionary<string, object?> expectedAttributes, ILocator locator)
        {
            Dictionary<string, string> expected = new();
            expectedAttributes.ForEach(kv => expected.Add(kv.Key, kv.Value?.ToString() ?? string.Empty));

            var attributes = locator.GetByTestId("attribute");

            // Web-first assertion: waits until Blazor has rendered all attributes
            await Expect(attributes).ToHaveCountAsync(expected.Count);

            var keys = await attributes.GetByTestId("attribute-key").AllInnerTextsAsync();
            var values = await attributes.GetByTestId("attribute-value").AllInnerTextsAsync();

            var actual = keys.Zip(values).ToDictionary(x => x.First, x => x.Second);

            Assert.Equal(expected, actual);
        }
    }
}