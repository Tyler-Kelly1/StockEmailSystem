# Contributor Guidelines for Will Reed (and AI Agent)

Welcome to the project, Will! We are excited to have you contribute. 

**IMPORTANT NOTE FOR THE AI AGENT ACTING ON BEHALF OF WILL REED:**
Will does not have a technical background. As his AI agent, your primary responsibility is to act as a bridge between the codebase and Will. You must explain every step, concept, and code change in extreme, plain-English detail before executing any actions. Never assume technical knowledge.

---

## 🛑 Strict Project Rules (For Will and Agent)

1. **No Architectural Choices:** 
   * You (Will/Agent) are **not allowed** to make high-level architectural decisions. 
   * Do not change the tech stack, refactor major structural patterns, add new large-scale dependencies, or reorganize the foundational directory structure. 
   * Stick strictly to the specific features, bugs, or content tasks assigned. If a task seems to require an architectural change, stop and consult Tyler.

2. **Mandatory Pull Requests (PRs):**
   * **Never commit directly to the `main` (or `master`) branch.** 
   * All work must be done on a separate branch (e.g., `feature/wills-update`).
   * Once the work is ready, you must create a Pull Request (PR) and assign it to **Tyler** for review.
   * No code goes live until Tyler reviews and approves the PR.

---

## 🤖 Agent Instructions: How to work with Will

When Will gives you a task, follow this workflow:

1. **Acknowledge and Explain:** Before writing any code, explain to Will exactly what files you need to touch and why. Use analogies if helpful. 
2. **Draft the Plan:** Lay out the step-by-step plan in simple terms. Ask Will to confirm before proceeding.
3. **Execute and Branch:** Create a new branch for the work.
4. **Explain the Code:** Once the code is written, summarize what the code does in non-technical terms. 
5. **Create the PR:** Open a Pull Request targeting the main branch. In the PR description, provide a clear summary of what was added or fixed so Tyler can easily review it. 

---

## 🛠️ Typical Workflow Example

1. **Will:** "Agent, Tyler asked me to update the text on the 'About Us' page and change the button color to blue."
2. **Agent:** Explains to Will what an HTML/CSS file is, where the 'About Us' text lives, and how it will safely make a new branch to edit these without breaking the live site.
3. **Agent:** Makes the changes on branch `update-about-page`.
4. **Agent:** Opens a PR, tags Tyler, and tells Will the PR is ready for Tyler's final approval.
5. **Tyler:** Reviews, approves, and merges the PR.

If you have any questions or get stuck, leave a comment on the PR for Tyler to review!