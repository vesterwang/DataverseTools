(function (globalScope) {
  "use strict";

  function norm(value) {
    return (value || "").toString().toLowerCase();
  }

  function parsePattern(value) {
    if (!value) {
      return null;
    }

    var mode = "contains";
    var rawText = value;
    var first = value[0];
    if (first === "^") {
      mode = "startsWith";
      rawText = value.substring(1);
    } else if (first === "%") {
      mode = "endsWith";
      rawText = value.substring(1);
    } else if (first === "=") {
      mode = "equals";
      rawText = value.substring(1);
    }

    var text = norm(rawText).trim();
    if (!text) {
      return null;
    }

    return { mode: mode, text: text };
  }

  function parseClause(token) {
    var negated = false;
    var value = token;
    if (value.startsWith("!")) {
      negated = true;
      value = value.substring(1);
    }

    if (!value) {
      return null;
    }

    var alternatives = value
      .split(",")
      .map(function (item) { return item.trim(); })
      .filter(function (item) { return item.length > 0; })
      .map(parsePattern)
      .filter(function (item) { return item !== null; });

    if (alternatives.length === 0) {
      return null;
    }

    return {
      negated: negated,
      alternatives: alternatives
    };
  }

  function compileSearchQuery(rawQuery) {
    var clauses = (rawQuery || "")
      .split(/\s+/)
      .map(function (item) { return item.trim(); })
      .filter(function (item) { return item.length > 0; })
      .map(parseClause)
      .filter(function (item) { return item !== null; });

    return { clauses: clauses };
  }

  function matchesPattern(target, pattern) {
    if (!target) {
      return false;
    }

    if (pattern.mode === "startsWith") {
      return target.startsWith(pattern.text);
    }

    if (pattern.mode === "endsWith") {
      return target.endsWith(pattern.text);
    }

    if (pattern.mode === "equals") {
      return target === pattern.text;
    }

    return target.includes(pattern.text);
  }

  function matchesAnyTarget(targets, clause) {
    for (var i = 0; i < targets.length; i++) {
      var normalizedTarget = norm(targets[i]);
      if (!normalizedTarget) {
        continue;
      }

      for (var j = 0; j < clause.alternatives.length; j++) {
        if (matchesPattern(normalizedTarget, clause.alternatives[j])) {
          return true;
        }
      }
    }

    return false;
  }

  function matchesQuery(targets, compiledQuery) {
    if (!compiledQuery || !compiledQuery.clauses || compiledQuery.clauses.length === 0) {
      return true;
    }

    for (var i = 0; i < compiledQuery.clauses.length; i++) {
      var clause = compiledQuery.clauses[i];
      var matched = matchesAnyTarget(targets, clause);
      if (clause.negated) {
        if (matched) {
          return false;
        }
      } else if (!matched) {
        return false;
      }
    }

    return true;
  }

  function getPositivePatterns(compiledQuery) {
    if (!compiledQuery || !compiledQuery.clauses) {
      return [];
    }

    var patterns = [];
    for (var i = 0; i < compiledQuery.clauses.length; i++) {
      var clause = compiledQuery.clauses[i];
      if (clause.negated) {
        continue;
      }

      for (var j = 0; j < (clause.alternatives || []).length; j++) {
        var pattern = clause.alternatives[j];
        if (pattern && pattern.text) {
          patterns.push(pattern);
        }
      }
    }

    return patterns;
  }

  function collectRangesForPattern(normalized, pattern) {
    var ranges = [];
    var needle = pattern.text;
    if (!needle) {
      return ranges;
    }

    if (pattern.mode === "equals") {
      if (normalized === needle) {
        ranges.push({ start: 0, end: normalized.length });
      }
      return ranges;
    }

    if (pattern.mode === "startsWith") {
      if (normalized.startsWith(needle)) {
        ranges.push({ start: 0, end: needle.length });
      }
      return ranges;
    }

    if (pattern.mode === "endsWith") {
      if (normalized.endsWith(needle)) {
        ranges.push({ start: Math.max(0, normalized.length - needle.length), end: normalized.length });
      }
      return ranges;
    }

    var index = normalized.indexOf(needle);
    while (index >= 0) {
      ranges.push({ start: index, end: index + needle.length });
      index = normalized.indexOf(needle, index + Math.max(1, needle.length));
    }

    return ranges;
  }

  function mergeRanges(ranges) {
    if (!ranges || ranges.length === 0) {
      return [];
    }

    var sorted = ranges.slice().sort(function (a, b) { return a.start - b.start; });
    var merged = [sorted[0]];
    for (var i = 1; i < sorted.length; i++) {
      var current = sorted[i];
      var last = merged[merged.length - 1];
      if (current.start <= last.end) {
        last.end = Math.max(last.end, current.end);
      } else {
        merged.push({ start: current.start, end: current.end });
      }
    }

    return merged;
  }

  function escapeHtml(value) {
    return (value || "")
      .replaceAll("&", "&amp;")
      .replaceAll("<", "&lt;")
      .replaceAll(">", "&gt;")
      .replaceAll("\"", "&quot;")
      .replaceAll("'", "&#39;");
  }

  function highlightText(value, patterns) {
    var text = (value || "").toString();
    if (!text || !patterns || patterns.length === 0) {
      return escapeHtml(text);
    }

    var normalized = norm(text);
    var ranges = [];
    for (var i = 0; i < patterns.length; i++) {
      ranges.push.apply(ranges, collectRangesForPattern(normalized, patterns[i]));
    }

    var merged = mergeRanges(ranges);
    if (merged.length === 0) {
      return escapeHtml(text);
    }

    var result = "";
    var cursor = 0;
    for (var j = 0; j < merged.length; j++) {
      var range = merged[j];
      if (range.start > cursor) {
        result += escapeHtml(text.substring(cursor, range.start));
      }

      result += "<mark class=\"match\">" + escapeHtml(text.substring(range.start, range.end)) + "</mark>";
      cursor = range.end;
    }

    if (cursor < text.length) {
      result += escapeHtml(text.substring(cursor));
    }

    return result;
  }

  function getActiveSources(text) {
    var sources = [];

    var fromFirst = text.match(/\bFROM\s+([A-Za-z0-9_]+)(?:\s+(?:AS\s+)?([A-Za-z0-9_]+))?/i);
    if (fromFirst && fromFirst[1]) {
      var table = fromFirst[1].toLowerCase();
      var alias = fromFirst[2] ? fromFirst[2].toLowerCase() : table;
      sources.push({ table: table, name: alias });
      if (alias !== table) {
        sources.push({ table: table, name: table });
      }
    }

    var joinMatches = text.matchAll(/\bINNER\s+JOIN\s+([A-Za-z0-9_]+)(?:\s+(?:AS\s+)?([A-Za-z0-9_]+))?/ig);
    for (var match of joinMatches) {
      if (match[1]) {
        var joinTable = match[1].toLowerCase();
        var joinAlias = match[2] ? match[2].toLowerCase() : joinTable;
        sources.push({ table: joinTable, name: joinAlias });
      }
    }

    if (sources.length === 0) {
      var selectFirst = text.match(/\bSELECT\b[\s\S]*?\bFROM\s+([A-Za-z0-9_]+)/i);
      if (selectFirst && selectFirst[1]) {
        var fallbackTable = selectFirst[1].toLowerCase();
        sources.push({ table: fallbackTable, name: fallbackTable });
      }
    }

    var unique = [];
    var seen = new Set();
    for (var i = 0; i < sources.length; i++) {
      var source = sources[i];
      var key = source.table + "|" + source.name;
      if (!seen.has(key)) {
        seen.add(key);
        unique.push(source);
      }
    }

    return unique;
  }

  function detectSourceQualifier(text) {
    var match = text.match(/([A-Za-z0-9_]+)\.[A-Za-z0-9_]*$/i);
    return match && match[1] ? match[1].toLowerCase() : null;
  }

  function detectCompletionContext(text) {
    var normalized = text.toUpperCase();
    if (/\bFROM\s+[A-Z0-9_]*$/i.test(normalized)) {
      return "from";
    }

    if (/\bINNER\s+JOIN\s+[A-Z0-9_]*$/i.test(normalized)) {
      return "join";
    }

    if (/\bON\s+[A-Z0-9_\.\s=]*$/i.test(normalized)) {
      return "on";
    }

    var tail = normalized.slice(-100);
    if (tail.includes("SELECT")) {
      return "select";
    }

    if (tail.includes("WHERE")) {
      return "where";
    }

    if (tail.includes("GROUP BY")) {
      return "group";
    }

    if (tail.includes("ORDER BY")) {
      return "order";
    }

    return "general";
  }

  function getCompletionTokenPrefix(text) {
    var input = (text || "").toString();
    var match = input.match(/[A-Za-z0-9_\.]+$/);
    return match ? match[0] : "";
  }

  function shouldIncludeUnqualifiedFieldSuggestions(sourceQualifier) {
    return !sourceQualifier;
  }

  function truncateText(text, maxChars) {
    if (!text || text.length <= maxChars) {
      return text;
    }

    return text.slice(0, Math.max(0, maxChars - 1)) + "\u2026";
  }

  function normalizeCardinality(value) {
    var normalized = (value || "").trim().toUpperCase();
    if (normalized === "ONE") {
      return "1";
    }

    if (normalized === "MANY") {
      return "N";
    }

    return normalized;
  }

  function normalizeFieldTypeName(value) {
    var normalized = (value || "").trim();
    if (!normalized) {
      return "Unknown";
    }

    return normalized.replace(/type$/i, "");
  }

  function tokens(text) {
    return norm(text).split(/\s+/).map(function (item) { return item.trim(); }).filter(function (item) { return item.length > 0; });
  }

  function includesAll(haystack, requiredTokens) {
    for (var i = 0; i < requiredTokens.length; i++) {
      if (!haystack.includes(requiredTokens[i])) {
        return false;
      }
    }

    return true;
  }

  var helpers = {
    compileSearchQuery: compileSearchQuery,
    matchesQuery: matchesQuery,
    getPositivePatterns: getPositivePatterns,
    highlightText: highlightText,
    escapeHtml: escapeHtml,
    getActiveSources: getActiveSources,
    detectSourceQualifier: detectSourceQualifier,
    detectCompletionContext: detectCompletionContext,
    getCompletionTokenPrefix: getCompletionTokenPrefix,
    shouldIncludeUnqualifiedFieldSuggestions: shouldIncludeUnqualifiedFieldSuggestions,
    truncateText: truncateText,
    normalizeCardinality: normalizeCardinality,
    normalizeFieldTypeName: normalizeFieldTypeName,
    tokens: tokens,
    includesAll: includesAll
  };

  if (typeof module !== "undefined" && module.exports) {
    module.exports = helpers;
  }

  globalScope.DataverseToolsTemplateHelpers = helpers;
})(typeof globalThis !== "undefined" ? globalThis : window);
