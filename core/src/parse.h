// Locale-independent text helpers for the CSV loaders.
// std::stof and stream extraction follow the process locale, which the host engine may change
// (a decimal-comma locale reads "0.2" as 0, and stream number parsing crashed inside Godot);
// std::from_chars never looks at the locale.
#pragma once
#include <charconv>
#include <stdexcept>
#include <string>
#include <vector>

namespace sharrum::parse {

inline std::string trim(const std::string& s) {
    size_t a = s.find_first_not_of(" \t\r\n"), b = s.find_last_not_of(" \t\r\n");
    return a == std::string::npos ? "" : s.substr(a, b - a + 1);
}

// Splits on sep and trims each part; keep_empty=false drops empty parts.
inline std::vector<std::string> split(const std::string& s, char sep, bool keep_empty = true) {
    std::vector<std::string> out;
    size_t start = 0;
    while (true) {
        size_t end = s.find(sep, start);
        std::string part = trim(s.substr(start, end == std::string::npos ? std::string::npos : end - start));
        if (keep_empty || !part.empty()) out.push_back(part);
        if (end == std::string::npos) break;
        start = end + 1;
    }
    return out;
}

// Splits a CSV line on commas; a field in double quotes may hold commas, and "" inside it is a quote.
inline std::vector<std::string> split_csv(const std::string& s) {
    std::vector<std::string> out;
    std::string cur;
    bool quoted = false, was_quoted = false;
    for (size_t i = 0; i < s.size(); ++i) {
        char c = s[i];
        if (quoted) {
            if (c == '"' && i + 1 < s.size() && s[i + 1] == '"') { cur += '"'; ++i; }
            else if (c == '"') quoted = false;
            else cur += c;
        } else if (c == '"' && trim(cur).empty()) { quoted = was_quoted = true; cur.clear(); }
        else if (c == ',') { out.push_back(was_quoted ? cur : trim(cur)); cur.clear(); was_quoted = false; }
        else cur += c;
    }
    out.push_back(was_quoted ? cur : trim(cur));
    return out;
}

// Parses the whole string as a number; throws std::invalid_argument like std::stof does.
template <typename T>
T num(const std::string& text) {
    std::string s = trim(text);
    T v{};
    const char* first = s.data();
    if (!s.empty() && s[0] == '+') ++first;
    auto [ptr, ec] = std::from_chars(first, s.data() + s.size(), v);
    if (ec != std::errc() || ptr != s.data() + s.size() || s.empty())
        throw std::invalid_argument("not a number: '" + text + "'");
    return v;
}

// Splits text into lines (handles \r\n).
inline std::vector<std::string> lines(const std::string& text) {
    std::vector<std::string> out;
    size_t start = 0;
    while (start <= text.size()) {
        size_t end = text.find('\n', start);
        if (end == std::string::npos) end = text.size();
        std::string line = text.substr(start, end - start);
        if (!line.empty() && line.back() == '\r') line.pop_back();
        out.push_back(line);
        start = end + 1;
    }
    return out;
}

}  // namespace sharrum::parse
