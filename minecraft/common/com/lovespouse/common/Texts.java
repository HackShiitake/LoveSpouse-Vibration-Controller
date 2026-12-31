package com.lovespouse.common;

import java.util.Arrays;
import java.util.List;

/** Picks one of five translations: Japanese, English, Chinese, Korean, Spanish. Anything else gets English. */
public final class Texts {
    private static final List<String> LANGUAGES = Arrays.asList("ja", "en", "zh", "ko", "es");

    private Texts() {
    }

    /** @param locale such as "ja_jp" or "en" */
    public static String pick(String locale, String... translations) {
        int i = locale == null || locale.length() < 2 ? -1 : LANGUAGES.indexOf(locale.substring(0, 2).toLowerCase(java.util.Locale.ROOT));
        return translations[i < 0 ? 1 : i];
    }
}
