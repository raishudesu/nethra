/** The same text as deployment/wifi-helper/DISCLAIMER.txt, which the installer shows. A test compares them. */
export const disclaimer = [
  "This installs a separate program on this PC. It reads the passwords of the Wi-Fi networks that are saved in Windows, and shows one in Nethra when you ask for it.",
  "It starts each time you sign in to Windows, and runs until you sign out or stop it.",
  "Anyone who can sign in to Nethra and knows the Nethra password can see every saved Wi-Fi password that the program can read, also from another device if you opened Nethra to your network.",
  "Whoever controls the Nethra server, or your Windows account on this PC, can get these passwords too. The limit of 10 passwords an hour only slows that down.",
  "The saved networks can include those of other people, a school or a workplace. Show or share only passwords that you are allowed to share.",
  "You can turn this off in the settings of Nethra at any time. That ends the access of the program at once, but does not remove it. To remove it, run deployment\\wifi-helper\\uninstall.ps1.",
];
