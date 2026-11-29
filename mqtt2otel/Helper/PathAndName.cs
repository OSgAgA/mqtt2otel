using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.Helper
{
    /// <summary>
    /// Represents a key that is splitted into a path and a name.
    /// </summary>
    /// <param name="key">The original key.</param>
    /// <param name="path">The path of the key.</param>
    /// <param name="name">The name of the key.</param>
    public class PathAndName(string key, string path, string name)
    {
        /// <summary>
        /// Gets the path of the key.
        /// </summary>
        public string Path { get; private set; } = path;

        /// <summary>
        /// Gets the name of the key.
        /// </summary>
        public string Name { get; private set; } = name;

        /// <summary>
        /// Gets the original key.
        /// </summary>
        public string Key { get; private set; } = key;
    }
}
