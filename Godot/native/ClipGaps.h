#pragma once
#include <cstdint>
#include <cstring>
#include <vector>

struct ClipGaps {
    static void close(std::vector<uint8_t>& bytes) {
        constexpr int Most = 4096, Header = 164, Alignment = 116;
        constexpr uint32_t Character = 0x10003, Generic = 0x10200;
        int at = int(word(bytes, 52));
        for (int i = 0; i < Most && at > 0 && size_t(at) + Header <= bytes.size(); ++i) {
            if (word(bytes, at + 44) == Character) close(bytes, at + int(word(bytes, at + 64)), at + int(word(bytes, at + 68)));
            else if (word(bytes, at + 44) == Generic && word(bytes, at + Alignment) <= 4) put(bytes, at + Alignment, 1);
            const int next = int(word(bytes, at + 4));
            if (next <= 0) break;
            at += next;
        }
    }

private:
    static uint32_t word(const std::vector<uint8_t>& bytes, size_t at) {
        uint32_t value = 0;
        if (at + 4 <= bytes.size()) std::memcpy(&value, bytes.data() + at, 4);
        return value;
    }

    static void put(std::vector<uint8_t>& bytes, size_t at, uint32_t value) { std::memcpy(bytes.data() + at, &value, 4); }

    static void close(std::vector<uint8_t>& bytes, int parts, int numbers) {
        if (parts <= 0 || numbers <= parts || size_t(numbers) + 4 > bytes.size()) return;
        const int count = int(word(bytes, numbers));
        if (count <= 0 || count > 32 || size_t(numbers) + 4 * (count + 1) > bytes.size()) return;
        int left = count;
        for (int part = parts, index = 0; part < numbers && index < left; part += 4) {
            const uint32_t has = word(bytes, part);
            if (has > 3) return;
            if (has == 2) {
                for (int i = index; i + 1 < left; ++i) put(bytes, numbers + 4 * (i + 1), word(bytes, numbers + 4 * (i + 2)));
                put(bytes, part, 0);
                put(bytes, numbers, uint32_t(--left));
            } else if (has & 2) ++index;
        }
    }
};
