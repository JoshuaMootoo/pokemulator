#ifndef SAVE_LISTENER_H
#define SAVE_LISTENER_H

/* Told when the game writes to its save memory. This is what melonDS carries around as "userdata". */
struct SaveListener {
	virtual void save_changed() = 0;

protected:
	~SaveListener() = default;
};

#endif
