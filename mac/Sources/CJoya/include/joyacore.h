// The detection engine (src/LayoutFixer.Bridge/Exports.cs). Call everything from the main thread.
#ifndef JOYACORE_H
#define JOYACORE_H
#include <stdint.h>

static const int32_t JOYA_PASS = 0;
static const int32_t JOYA_EDIT_THEN_KEY = 1;
static const int32_t JOYA_EDIT_INSTEAD_OF_KEY = 2;
static const int32_t JOYA_MANUAL = 3;
static const int32_t JOYA_SHIFT = 1;
static const int32_t JOYA_COMMAND = 2;
static const int32_t JOYA_OPTION = 4;
static const int32_t JOYA_CONTROL = 8;
static const int32_t JOYA_CAPS_LOCK = 16;
static const int32_t JOYA_APP_NORMAL = 0;
static const int32_t JOYA_APP_CAREFUL = 1;
static const int32_t JOYA_APP_OFF = 2;

int32_t joya_start(const char *settings_file);
void joya_add_key(int32_t hebrew, int32_t key_code, int32_t modifiers, uint16_t ch);
uint16_t joya_char(int32_t hebrew, int32_t key_code, int32_t shift);
int32_t joya_key(int32_t key_code, int32_t is_down, int32_t modifiers, int32_t hebrew, int32_t paused, int64_t time_ms);
int32_t joya_manual(int64_t time_ms);
int32_t joya_convert(const uint16_t *text, int32_t length);
int32_t joya_edit(int32_t *backspaces, int32_t *hebrew, uint16_t *text, int32_t capacity);
int32_t joya_edit_caps_off(void);
int32_t joya_edit_before(uint16_t *text, int32_t capacity);
void joya_applied(void);
void joya_declined(void);
void joya_reset(void);
int32_t joya_enabled(void);
void joya_set_enabled(int32_t enabled);
int32_t joya_set_app(const char *bundle_id);
void joya_set_app_mode(const char *bundle_id, int32_t mode);
int32_t joya_fix_count(void);
int32_t joya_recent(int32_t index, uint16_t *text, int32_t capacity);
int32_t joya_learn(const uint16_t *text, int32_t length); // any thread
int32_t joya_my_words(void);
void joya_forget_my_words(void);
int32_t joya_password_prompt(const uint16_t *line, int32_t length);
void joya_flush(void);

#endif
