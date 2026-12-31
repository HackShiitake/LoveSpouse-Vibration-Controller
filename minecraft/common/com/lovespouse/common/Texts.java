package com.lovespouse.common;

import java.util.Arrays;
import java.util.List;

/** Picks one of six translations: Japanese, English, Chinese, Korean, Spanish, Tagalog. Anything else gets English. */
public final class Texts {
    private static final List<String> LANGUAGES = Arrays.asList("ja", "en", "zh", "ko", "es", "tl");

    private Texts() {
    }

    /** @param locale such as "ja_jp" or "en" */
    public static String pick(String locale, String... translations) {
        String language = locale == null ? "" : locale.toLowerCase(java.util.Locale.ROOT).split("[-_]")[0];
        int i = LANGUAGES.indexOf(language.equals("fil") ? "tl" : language);
        return translations[i < 0 ? 1 : i];
    }
}
