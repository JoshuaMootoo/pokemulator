/* What melonDS needs from the system it runs on. Wi-Fi, cameras, the microphone and cartridge add-ons are left out. */
#include "save_listener.h"

#include <chrono>
#include <condition_variable>
#include <cstdio>
#include <functional>
#include <mutex>
#include <string>
#include <thread>

#ifndef _WIN32
#include <dlfcn.h>
#endif

#include "Platform.h"

namespace melonDS::Platform {

void SignalStop(StopReason, void*) {}

/* Files. Only DSi features and memory card adapters use these, and neither is on. */

std::string GetLocalFilePath(const std::string& filename) { return filename; }
FileHandle* OpenFile(const std::string&, FileMode) { return nullptr; }
FileHandle* OpenLocalFile(const std::string&, FileMode) { return nullptr; }
bool FileExists(const std::string&) { return false; }
bool LocalFileExists(const std::string&) { return false; }
bool CheckFileWritable(const std::string&) { return false; }
bool CheckLocalFileWritable(const std::string&) { return false; }
bool CloseFile(FileHandle*) { return false; }
bool IsEndOfFile(FileHandle*) { return true; }
bool FileReadLine(char*, int, FileHandle*) { return false; }
u64 FilePosition(FileHandle*) { return 0; }
bool FileSeek(FileHandle*, s64, FileSeekOrigin) { return false; }
void FileRewind(FileHandle*) {}
u64 FileRead(void*, u64, u64, FileHandle*) { return 0; }
bool FileFlush(FileHandle*) { return false; }
u64 FileWrite(const void*, u64, u64, FileHandle*) { return 0; }
u64 FileWriteFormatted(FileHandle*, const char*, ...) { return 0; }
u64 FileLength(FileHandle*) { return 0; }

void Log(LogLevel, const char*, ...) {}

/* Threads, used to draw 3D alongside the rest of the game. */

struct Thread { std::thread thread; };
Thread* Thread_Create(std::function<void()> func) { return new Thread { std::thread(std::move(func)) }; }
void Thread_Wait(Thread* thread) {
	if (thread->thread.joinable()) {
		thread->thread.join();
	}
}
void Thread_Free(Thread* thread) {
	Thread_Wait(thread);
	delete thread;
}

struct Semaphore {
	std::mutex mutex;
	std::condition_variable changed;
	int count = 0;
};
Semaphore* Semaphore_Create() { return new Semaphore; }
void Semaphore_Free(Semaphore* sema) { delete sema; }
void Semaphore_Reset(Semaphore* sema) {
	std::lock_guard lock(sema->mutex);
	sema->count = 0;
}
void Semaphore_Wait(Semaphore* sema) {
	std::unique_lock lock(sema->mutex);
	sema->changed.wait(lock, [sema] { return sema->count > 0; });
	--sema->count;
}
bool Semaphore_TryWait(Semaphore* sema, int timeout_ms) {
	std::unique_lock lock(sema->mutex);
	if (!sema->changed.wait_for(lock, std::chrono::milliseconds(timeout_ms), [sema] { return sema->count > 0; })) {
		return false;
	}
	--sema->count;
	return true;
}
void Semaphore_Post(Semaphore* sema, int count) {
	{
		std::lock_guard lock(sema->mutex);
		sema->count += count;
	}
	sema->changed.notify_all();
}

struct Mutex { std::mutex mutex; };
Mutex* Mutex_Create() { return new Mutex; }
void Mutex_Free(Mutex* mutex) { delete mutex; }
void Mutex_Lock(Mutex* mutex) { mutex->mutex.lock(); }
void Mutex_Unlock(Mutex* mutex) { mutex->mutex.unlock(); }
bool Mutex_TryLock(Mutex* mutex) { return mutex->mutex.try_lock(); }

void Sleep(u64 usecs) { std::this_thread::sleep_for(std::chrono::microseconds(usecs)); }

template <typename Unit> static u64 clock_in() {
	return (u64) std::chrono::duration_cast<Unit>(std::chrono::steady_clock::now().time_since_epoch()).count();
}
u64 GetMSCount() { return clock_in<std::chrono::milliseconds>(); }
u64 GetUSCount() { return clock_in<std::chrono::microseconds>(); }

/* System libraries, which melonDS needs on Android to ask for memory. */

#ifdef _WIN32
DynamicLibrary* DynamicLibrary_Load(const char*) { return nullptr; }
void DynamicLibrary_Unload(DynamicLibrary*) {}
void* DynamicLibrary_LoadFunction(DynamicLibrary*, const char*) { return nullptr; }
#else
DynamicLibrary* DynamicLibrary_Load(const char* lib) { return static_cast<DynamicLibrary*>(dlopen(lib, RTLD_NOW)); }
void DynamicLibrary_Unload(DynamicLibrary* lib) { dlclose(lib); }
void* DynamicLibrary_LoadFunction(DynamicLibrary* lib, const char* name) { return dlsym(lib, name); }
#endif

/* Saving */

void WriteNDSSave(const u8*, u32, u32, u32, void* userdata) {
	if (userdata) {
		static_cast<SaveListener*>(userdata)->save_changed();
	}
}
void WriteGBASave(const u8*, u32, u32, u32, void*) {}
void WriteFirmware(const Firmware&, u32, u32, void*) {}
void WriteDateTime(int, int, int, int, int, int, void*) {}

/* Everything left out */

void MP_Begin(void*) {}
void MP_End(void*) {}
int MP_SendPacket(u8*, int, u64, void*) { return 0; }
int MP_RecvPacket(u8*, u64*, void*) { return 0; }
int MP_SendCmd(u8*, int, u64, void*) { return 0; }
int MP_SendReply(u8*, int, u64, u16, void*) { return 0; }
int MP_SendAck(u8*, int, u64, void*) { return 0; }
int MP_RecvHostPacket(u8*, u64*, void*) { return 0; }
u16 MP_RecvReplies(u8*, u64, u16, void*) { return 0; }
int Net_SendPacket(u8*, int, void*) { return 0; }
int Net_RecvPacket(u8*, void*) { return 0; }
void Camera_Start(int, void*) {}
void Camera_Stop(int, void*) {}
void Camera_CaptureFrame(int, u32*, int, int, bool, void*) {}
void Mic_Start(void*) {}
void Mic_Stop(void*) {}
int Mic_ReadInput(s16*, int, void*) { return 0; }
AACDecoder* AAC_Init() { return nullptr; }
void AAC_DeInit(AACDecoder*) {}
bool AAC_Configure(AACDecoder*, int, int) { return false; }
bool AAC_DecodeFrame(AACDecoder*, const void*, int, void*, int) { return false; }
bool Addon_KeyDown(KeyType, void*) { return false; }
void Addon_RumbleStart(u32, void*) {}
void Addon_RumbleStop(void*) {}
float Addon_MotionQuery(MotionQueryType, void*) { return 0; }

} // namespace melonDS::Platform
